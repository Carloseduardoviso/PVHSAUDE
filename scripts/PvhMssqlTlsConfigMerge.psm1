# Pure byte planner only: this module performs no file writes, network, subprocesses, or SQL.
Set-StrictMode -Version Latest
$script:Utf8=[Text.UTF8Encoding]::new($false,$true)
$script:Desired=[ordered]@{
 forceencryption='1'
 tlscert='/var/opt/mssql/pvh-server.crt'
 tlskey='/var/opt/mssql/pvh-server.key'
 tlsprotocols='1.2'
}
function Fail-PvhTlsConfig([string]$Code){throw ('PVH_TLS_CONFIG_'+$Code)}
function Get-PvhTlsHash([byte[]]$Bytes){[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes))}
function Test-PvhTlsBytes([byte[]]$A,[byte[]]$B){
 if($A.Length -ne $B.Length){return $false}
 return [Convert]::ToHexString($A) -ceq [Convert]::ToHexString($B)
}
function Test-PvhTlsOriginalValue([string]$Key,[string]$Value){
 switch -CaseSensitive ($Key){
  'forceencryption' {return $Value -cmatch '^[01]$'}
  'tlscert' {return $Value -cmatch '^/[A-Za-z0-9_./-]+$' -and $Value -cnotmatch '(?:^|/)\.\.?(?:/|$)|//|/$'}
  'tlskey' {return $Value -cmatch '^/[A-Za-z0-9_./-]+$' -and $Value -cnotmatch '(?:^|/)\.\.?(?:/|$)|//|/$'}
  'tlsprotocols' {
   if($Value -cnotmatch '^1\.[0-3](?:[ \t]*,[ \t]*1\.[0-3]){0,3}$'){return $false}
   $versions=@($Value.Split(',')|ForEach-Object {$_.Trim()})
   return @($versions|Sort-Object -Unique).Count -eq $versions.Count
  }
  default {return $false}
 }
}
function New-PvhMssqlTlsConfigPlan {
 [CmdletBinding()]
 param(
  [Parameter(Mandatory)][bool]$OriginalPresent,
  [Parameter(Mandatory)][AllowEmptyCollection()][byte[]]$OriginalBytes
 )
 if($OriginalBytes.Length -gt 65536 -or (!$OriginalPresent -and $OriginalBytes.Length -ne 0)){Fail-PvhTlsConfig 'ORIGINAL_SCOPE'}
 $bom=$OriginalBytes.Length -ge 3 -and $OriginalBytes[0] -eq 239 -and $OriginalBytes[1] -eq 187 -and $OriginalBytes[2] -eq 191
 $offset=0;if($bom){$offset=3}
 try{$source=$script:Utf8.GetString($OriginalBytes,$offset,$OriginalBytes.Length-$offset)}
 catch{Fail-PvhTlsConfig 'ENCODING'}
 if($source -cmatch '[\x00-\x08\x0B\x0C\x0E-\x1F\x7F-\x9F\p{Cf}]'){Fail-PvhTlsConfig 'CONTROL'}
 [byte[]]$roundtrip=$script:Utf8.GetBytes($source)
 if($bom){$roundtrip=[byte[]](@(239,187,191)+$roundtrip)}
 if(!(Test-PvhTlsBytes $OriginalBytes $roundtrip)){Fail-PvhTlsConfig 'ENCODING'}
 $crlf=[string][char]13+[char]10;$lf=[string][char]10
 $hasCrlf=$source.Contains($crlf)
 if($source -cmatch '\r(?!\n)' -or ($hasCrlf -and $source -cmatch '(?<!\r)\n')){Fail-PvhTlsConfig 'NEWLINE'}
 $newline=$lf;if($hasCrlf){$newline=$crlf}
 $endNewline=$source.EndsWith($newline,[StringComparison]::Ordinal)
 $lines=[Collections.Generic.List[string]]::new()
 if($source.Length){
  $parts=$source.Split(@($newline),[StringSplitOptions]::None)
  $limit=$parts.Length;if($endNewline){$limit--}
  for($i=0;$i -lt $limit;$i++){$lines.Add($parts[$i])}
 }
 $sections=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $keys=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 $changed=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 $section=$null;$networkStart=-1;$networkEnd=-1
 for($i=0;$i -lt $lines.Count;$i++){
  $line=$lines[$i]
  if($line -cmatch '^[ \t]*(?:[#;].*)?$'){continue}
  if($line -cmatch '^\[([A-Za-z0-9_.-]+)\][ \t]*$'){
   $name=$Matches[1]
   if($name -ieq 'DEFAULT' -or ($name -ieq 'network' -and $name -cne 'network')){Fail-PvhTlsConfig 'SECTION_ALIAS'}
   if(!$sections.Add($name)){Fail-PvhTlsConfig 'SECTION_DUPLICATE'}
   if($section -ceq 'network'){$networkEnd=$i}
   $section=$name;$keys.Clear()
   if($section -ceq 'network'){$networkStart=$i}
   continue
  }
  if($null -eq $section -or $line -cnotmatch '^([A-Za-z0-9_.-]+)([ \t]*=[ \t]*)(.*?)([ \t]*)$'){Fail-PvhTlsConfig 'LINE_SHAPE'}
  $key=$Matches[1];$separator=$Matches[2];$value=$Matches[3];$suffix=$Matches[4]
  if(!$keys.Add($key)){Fail-PvhTlsConfig 'KEY_DUPLICATE'}
  if($section -cne 'network'){continue}
  $canonical=$key.ToLowerInvariant()
  if(!$script:Desired.Contains($canonical)){continue}
  if($key -cne $canonical){Fail-PvhTlsConfig 'KEY_ALIAS'}
  if(!(Test-PvhTlsOriginalValue $canonical $value)){Fail-PvhTlsConfig 'TLS_VALUE'}
  $null=$seen.Add($canonical)
  $target=[string]$script:Desired[$canonical]
  if($value -cne $target){
   $lines[$i]=$key+$separator+$target+$suffix
   $null=$changed.Add($canonical)
  }
 }
 if($section -ceq 'network'){$networkEnd=$lines.Count}
 $missing=@($script:Desired.Keys|Where-Object {!$seen.Contains($_)})
 $newEnd=$endNewline
 if($networkStart -lt 0){
  $lines.Add('[network]')
  foreach($key in $missing){$lines.Add($key+' = '+$script:Desired[$key])}
  $newEnd=$true
 }elseif($missing.Count){
  if($networkEnd -le $networkStart){Fail-PvhTlsConfig 'SECTION_BOUNDARY'}
  $insertion=$networkEnd
  foreach($key in $missing){$lines.Insert($insertion,$key+' = '+$script:Desired[$key]);$insertion++}
  if($networkEnd -eq ($lines.Count-$missing.Count)){$newEnd=$true}
 }
 $candidate=[string]::Join($newline,$lines)
 if($newEnd){$candidate+=$newline}
 [byte[]]$candidateBytes=$script:Utf8.GetBytes($candidate)
 if($bom){$candidateBytes=[byte[]](@(239,187,191)+$candidateBytes)}
 # Reserve bounded output headroom for the four fixed additions.
 if($candidateBytes.Length -gt 66048){Fail-PvhTlsConfig 'CANDIDATE_SCOPE'}
 $originalHash=$null;if($OriginalPresent){$originalHash=Get-PvhTlsHash $OriginalBytes}
 $receipt=[pscustomobject][ordered]@{
  Version='PVH_TLS_CONFIG_PLAN_V1'
  OriginalPresent=$OriginalPresent
  OriginalLength=$OriginalBytes.Length
  OriginalSha256=$originalHash
  CandidateLength=$candidateBytes.Length
  CandidateSha256=Get-PvhTlsHash $candidateBytes
  ChangedKeys=@($script:Desired.Keys|Where-Object {$changed.Contains($_)})
  AddedKeys=@($missing)
 }
 return [pscustomobject]@{CandidateBytes=$candidateBytes;Receipt=$receipt}
}
function Get-PvhMssqlTlsConfigRollback {
 [CmdletBinding()]
 param(
  [Parameter(Mandatory)][psobject]$Receipt,
  [Parameter(Mandatory)][bool]$OriginalPresent,
  [Parameter(Mandatory)][AllowEmptyCollection()][byte[]]$OriginalBytes,
  [Parameter(Mandatory)][AllowEmptyCollection()][byte[]]$CurrentBytes
 )
 if($CurrentBytes.Length -gt 66048){Fail-PvhTlsConfig 'CURRENT_SCOPE'}
 # A receipt is metadata, not an authority. Recompute the full deterministic plan from
 # the separately preserved original bytes and compare the actual candidate bytes.
 $plan=New-PvhMssqlTlsConfigPlan -OriginalPresent $OriginalPresent -OriginalBytes $OriginalBytes
 $fields=@('Version','OriginalPresent','OriginalLength','OriginalSha256','CandidateLength','CandidateSha256','ChangedKeys','AddedKeys')
 $names=@($Receipt.PSObject.Properties.Name)
 if($names.Count -ne $fields.Count -or @($names|Where-Object {$_ -cnotin $fields}).Count){Fail-PvhTlsConfig 'RECEIPT_SHAPE'}
 if($Receipt.Version -isnot [string] -or $Receipt.OriginalPresent -isnot [bool] -or
    ($Receipt.OriginalLength -isnot [int] -and $Receipt.OriginalLength -isnot [long]) -or
    ($Receipt.CandidateLength -isnot [int] -and $Receipt.CandidateLength -isnot [long]) -or
    ($null -ne $Receipt.OriginalSha256 -and $Receipt.OriginalSha256 -isnot [string]) -or
    $Receipt.CandidateSha256 -isnot [string] -or $Receipt.ChangedKeys -isnot [array] -or $Receipt.AddedKeys -isnot [array]){
  Fail-PvhTlsConfig 'RECEIPT_SHAPE'
 }
 foreach($name in @('ChangedKeys','AddedKeys')){
  if($Receipt.$name.Count -gt 4 -or @($Receipt.$name|Where-Object {$_ -isnot [string] -or $_ -cnotin $script:Desired.Keys}).Count){Fail-PvhTlsConfig 'RECEIPT_SCOPE'}
 }
 $actual=[ordered]@{};foreach($field in $fields){$actual[$field]=$Receipt.$field}
 if((ConvertTo-Json -InputObject $actual -Depth 3 -Compress) -cne (ConvertTo-Json -InputObject $plan.Receipt -Depth 3 -Compress)){Fail-PvhTlsConfig 'RECEIPT_DRIFT'}
 if(!(Test-PvhTlsBytes $CurrentBytes $plan.CandidateBytes)){Fail-PvhTlsConfig 'CURRENT_DRIFT'}
 return [pscustomobject]@{Present=$OriginalPresent;Bytes=[byte[]]$OriginalBytes.Clone()}
}
Export-ModuleMember -Function New-PvhMssqlTlsConfigPlan,Get-PvhMssqlTlsConfigRollback
