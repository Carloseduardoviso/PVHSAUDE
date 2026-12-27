Set-StrictMode -Version Latest
function Convert-PvhEfPrivateIpv4([string]$Value){
 if($Value -cnotmatch '^(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})$'){throw 'HELPER_IPV4'}
 $o=@($Value.Split('.')|ForEach-Object{[int]$_})
 if(@($o|Where-Object{$_ -lt 0 -or $_ -gt 255}).Count -or !($o[0] -eq 10 -or ($o[0] -eq 172 -and $o[1] -ge 16 -and $o[1] -le 31) -or ($o[0] -eq 192 -and $o[1] -eq 168))){throw 'HELPER_IPV4'}
 return [long]$o[0]*16777216+[long]$o[1]*65536+[long]$o[2]*256+$o[3]
}
function Get-PvhEfFixtureHelperEndpoint {
 [CmdletBinding()]
 param([Parameter(Mandatory)][string]$Before,[Parameter(Mandatory)][string]$After,
       [Parameter(Mandatory)][string]$SqlId,[Parameter(Mandatory)][string]$ClientId,[Parameter(Mandatory)][string]$HelperId,
       [Parameter(Mandatory)][string]$SqlIp,[Parameter(Mandatory)][string]$ClientIp,
       [Parameter(Mandatory)][int]$Prefix,[Parameter(Mandatory)][string]$Gateway)
 if($Before.Length -gt 1024 -or $After.Length -gt 1536 -or $Prefix -lt 8 -or $Prefix -gt 30){throw 'HELPER_MEMBERSHIP'}
 foreach($id in @($SqlId,$ClientId,$HelperId)){if($id -cnotmatch '^[a-f0-9]{64}$' -or $id -ceq ('0'*64)){throw 'HELPER_MEMBER_ID'}}
 if(@(@($SqlId,$ClientId,$HelperId)|Sort-Object -Unique).Count -ne 3){throw 'HELPER_MEMBER_ID'}
 $expectedSql=Convert-PvhEfPrivateIpv4 $SqlIp;$expectedClient=Convert-PvhEfPrivateIpv4 $ClientIp;$gw=Convert-PvhEfPrivateIpv4 $Gateway
 $size=[long][math]::Pow(2,32-$Prefix);$network=$expectedSql-($expectedSql%$size);$broadcast=$network+$size-1
 if($expectedClient -le $network -or $expectedClient -ge $broadcast -or $expectedSql -le $network -or $expectedSql -ge $broadcast -or $gw -le $network -or $gw -ge $broadcast -or @(@($expectedSql,$expectedClient,$gw)|Sort-Object -Unique).Count -ne 3){throw 'HELPER_SUBNET'}
 function Parse-Members([string]$Text,[int]$Expected){
  $lines=@($Text -split '\r?\n'|Where-Object{$_})
  if($lines.Count -ne $Expected){throw 'HELPER_MEMBERSHIP'}
  $records=@{};$ends=@{};$ips=@{}
  foreach($line in $lines){
   if($line -cnotmatch '^([a-f0-9]{64})\|([a-f0-9]{64})\|([^/|]+)/([1-9][0-9]?)$'){throw 'HELPER_MEMBER_RECORD'}
   $id=$Matches[1];$ep=$Matches[2];$ip=$Matches[3];$pr=[int]$Matches[4]
   if($id -ceq ('0'*64) -or $ep -ceq ('0'*64) -or $pr -ne $Prefix -or $records.ContainsKey($id) -or $ends.ContainsKey($ep) -or $ips.ContainsKey($ip)){throw 'HELPER_MEMBER_RECORD'}
   $n=Convert-PvhEfPrivateIpv4 $ip
   if($n -le $network -or $n -ge $broadcast -or $n -eq $gw){throw 'HELPER_SUBNET'}
   $records[$id]=[pscustomobject]@{Id=$id;EndpointId=$ep;Ip=$ip;Record=$line};$ends[$ep]=$true;$ips[$ip]=$true
  }
  return $records
 }
 $b=Parse-Members $Before 2;$a=Parse-Members $After 3
 if(!$b.ContainsKey($SqlId) -or !$b.ContainsKey($ClientId) -or $b[$SqlId].Ip -cne $SqlIp -or $b[$ClientId].Ip -cne $ClientIp -or
    !$a.ContainsKey($SqlId) -or !$a.ContainsKey($ClientId) -or !$a.ContainsKey($HelperId) -or
    $a[$SqlId].Record -cne $b[$SqlId].Record -or $a[$ClientId].Record -cne $b[$ClientId].Record){throw 'HELPER_MEMBER_CHANGED'}
 return [pscustomobject]@{Ip=$a[$HelperId].Ip;EndpointId=$a[$HelperId].EndpointId;Prefix=$Prefix}
}
function Get-PvhEfFixtureReceipt {
 [CmdletBinding()]
 param([Parameter(Mandatory)][int]$ExitCode,[Parameter(Mandatory)][AllowEmptyString()][string]$Text,[ValidateSet(1,2)][int]$ExpectedPending=1)
 $expectedSuccess="PVH_EF_MIGRATIONS_OK|60|PENDING_$ExpectedPending"
 $invalid=[pscustomobject]@{Valid=$false;Success=$false;IdentityVerified=$false;Progress=$null;Failure=$null}
 if($Text.Length -gt 32768){return $invalid}
 $progress=Get-PvhApiMigrationProgress $Text
 if(!$progress.Valid){return $invalid}
 $lines=@($Text -split '\r?\n'|ForEach-Object{$_.Trim()})
 $identity=@($lines|Where-Object{$_ -ceq 'PVH_EF_IDENTITY_OK'}).Count
 $success=@($lines|Where-Object{$_ -ceq $expectedSuccess}).Count
 $blocked=@($lines|Where-Object{$_ -match 'PVH_EF_BLOCKED'})
 if(@($lines|Where-Object{$_ -match 'PVH_EF_IDENTITY_OK' -and $_ -cne 'PVH_EF_IDENTITY_OK'}).Count -or
    @($lines|Where-Object{$_ -match 'PVH_EF_MIGRATIONS_OK' -and $_ -cne $expectedSuccess}).Count -or
    $identity -gt 1 -or $success -gt 1 -or $blocked.Count -gt 1){return $invalid}
 if($ExitCode -eq 0){
  if($identity -ne 1 -or $success -ne 1 -or $blocked.Count -ne 0 -or !$progress.Complete){return $invalid}
  return [pscustomobject]@{Valid=$true;Success=$true;IdentityVerified=$true;Progress=$progress;Failure=$null}
 }
 if($success -ne 0 -or $blocked.Count -ne 1 -or $blocked[0] -cnotmatch '^PVH_EF_BLOCKED\|([A-Z_]+)\|(0|[1-9][0-9]?)\|([A-Z_]+(?:_[0-9]{2})?)\|(none|-?[0-9]+(?:,-?[0-9]+){0,3})\|(true|false)$'){return $invalid}
 $stage=$Matches[1];$ordinal=[int]$Matches[2];$category=$Matches[3];$rawNumbers=$Matches[4];$unknown=$Matches[5] -ceq 'true'
 $stages=@('ARGUMENTS','INPUT','TLS_CONNECT','SQL_IDENTITY','CATALOG','BEFORE','MIGRATE','AFTER','FINAL')
 $faults=@('ARGUMENTS_DENIED','INPUT_SIZE','INPUT_SHAPE','INPUT_JSON','FIXTURE_GUID','FIXTURE_IPV4','FIXTURE_PASSWORD','LINUX_REQUIRED','INPUT_FILE','MIGRATION_CATALOG','MIGRATION_PREFIX','CONNECTION_REOPEN_DENIED','COMMAND_FENCE','APPLICATION_ACCOUNT_DENIED','CONNECTION_IDENTITY','SQL_IDENTITY','SQL_PRIVILEGE_FENCE','SQL_FILES_OR_FRESHNESS','SQL_SESSION_OPTIONS','SQL_IDENTITY_CHANGED','SQL_IDENTITY_AMBIGUOUS','FINAL_PENDING','CANCELLED','RUNTIME_OTHER','SQL_SET_SESSION_RUNTIME','SQL_IDENTITY_CONNECTION_RUNTIME','SQL_IDENTITY_EXEC_RUNTIME','SQL_IDENTITY_ROW_RUNTIME','SQL_IDENTITY_METADATA_RUNTIME','SQL_IDENTITY_VALUE_RUNTIME','SQL_IDENTITY_DISPOSAL_RUNTIME','SQL_IDENTITY_SHAPE','SQL_IDENTITY_ROW')
 foreach($kind in @('TYPE','NULL','VALUE')){for($i=0;$i -lt 35;$i++){$faults+=('SQL_IDENTITY_'+$kind+'_'+$i.ToString('D2',[Globalization.CultureInfo]::InvariantCulture))}}
 $known=@{1934='SQL_SET_OPTIONS';102='SQL_SYNTAX';156='SQL_SYNTAX';207='SQL_SCHEMA_OBJECT';208='SQL_SCHEMA_OBJECT';2714='SQL_SCHEMA_EXISTS';3728='SQL_SCHEMA_CONSTRAINT';3701='SQL_SCHEMA_OBJECT';15248='SQL_RENAME';547='SQL_CONSTRAINT';2601='SQL_DUPLICATE';2627='SQL_DUPLICATE';229='SQL_PERMISSION';262='SQL_PERMISSION';15151='SQL_PERMISSION';18456='SQL_AUTH';4060='SQL_DATABASE';50001='SQL_MIGRATION_GUARD';51000='SQL_FIXTURE_GUARD';1750='SQL_CONSTRAINT';1776='SQL_CONSTRAINT';1785='SQL_CONSTRAINT';4902='SQL_SCHEMA_OBJECT';5074='SQL_DEPENDENCY';4922='SQL_DEPENDENCY';515='SQL_NULL';2628='SQL_TRUNCATION';1205='SQL_DEADLOCK';1222='SQL_LOCK_TIMEOUT';(-2)='SQL_TIMEOUT';1832='SQL_DATABASE';5120='SQL_DATABASE'}
 if($stage -cnotin $stages -or $ordinal -lt 0 -or $ordinal -gt 60){return $invalid}
 if($category -ceq 'SQL_SET_SESSION_RUNTIME' -and $stage -cne 'SQL_IDENTITY'){return $invalid}
 if(($category -cmatch '^SQL_IDENTITY_(?:TYPE|NULL|VALUE)_[0-9]{2}$' -or $category -cin @('SQL_IDENTITY_CONNECTION_RUNTIME','SQL_IDENTITY_EXEC_RUNTIME','SQL_IDENTITY_ROW_RUNTIME','SQL_IDENTITY_METADATA_RUNTIME','SQL_IDENTITY_VALUE_RUNTIME','SQL_IDENTITY_DISPOSAL_RUNTIME','SQL_IDENTITY_SHAPE','SQL_IDENTITY_ROW')) -and $stage -cnotin @('SQL_IDENTITY','BEFORE','AFTER','FINAL')){return $invalid}
 $numbers=@();if($rawNumbers -cne 'none'){try{$numbers=@($rawNumbers.Split(',')|ForEach-Object{[int]$_})}catch{return $invalid}}
 if($numbers.Count -gt 4 -or @($numbers|Where-Object{!$known.ContainsKey($_)}).Count -or
    ($numbers.Count -gt 0 -and (($numbers|Sort-Object -Unique) -join ',') -cne $rawNumbers)){return $invalid}
 if($category -cin $faults){if($numbers.Count -ne 0 -or $unknown){return $invalid}}
 elseif($category -ceq 'SQL_MULTIPLE_KNOWN'){if($numbers.Count -lt 2 -or $unknown){return $invalid}}
 elseif($category -ceq 'SQL_OTHER'){if(!$unknown){return $invalid}}
 elseif($category -cin @('SQL_ERROR_LIMIT','SQL_FAILURE_OTHER')){if(!$unknown -or $numbers.Count -ne 0){return $invalid}}
 elseif($category -cin @($known.Values)){if($numbers.Count -ne 1 -or $unknown -or $known[$numbers[0]] -cne $category){return $invalid}}
 else{return $invalid}
 if($stage -cin @('ARGUMENTS','INPUT','TLS_CONNECT','SQL_IDENTITY','CATALOG')){
  if($ordinal -ne 0 -or $progress.LastCompleted -ne 0 -or $null -ne $progress.ActiveIndex){return $invalid}
  if(($stage -ceq 'CATALOG' -and $identity -ne 1) -or ($stage -cne 'CATALOG' -and $identity -ne 0)){return $invalid}
 }elseif($stage -ceq 'BEFORE'){
  if($identity -ne 1 -or $ordinal -lt 1 -or $progress.LastCompleted -ne $ordinal-1 -or $null -ne $progress.ActiveIndex){return $invalid}
 }elseif($stage -cin @('MIGRATE','AFTER')){
  if($identity -ne 1 -or $ordinal -lt 1 -or $progress.LastCompleted -ne $ordinal-1 -or $progress.ActiveIndex -ne $ordinal){return $invalid}
 }elseif($stage -ceq 'FINAL'){
  if($identity -ne 1 -or $ordinal -ne 60 -or !$progress.Complete){return $invalid}
 }
 return [pscustomobject]@{Valid=$true;Success=$false;IdentityVerified=($identity -eq 1);Progress=$progress;Failure=[pscustomobject]@{Stage=$stage;Ordinal=$ordinal;Category=$category;KnownNumbers=$numbers;Unknown=$unknown}}
}
Export-ModuleMember -Function Get-PvhEfFixtureHelperEndpoint,Get-PvhEfFixtureReceipt
