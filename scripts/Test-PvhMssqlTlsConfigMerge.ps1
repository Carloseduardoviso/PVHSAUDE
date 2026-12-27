$ErrorActionPreference='Stop'
$module=Join-Path $PSScriptRoot 'PvhMssqlTlsConfigMerge.psm1'
if(!(Test-Path -LiteralPath $module -PathType Leaf)){
 Write-Host 'RED_FEATURE_MISSING: PvhMssqlTlsConfigMerge';exit 1
}
Import-Module $module -Force
$script:checks=0
function Check([bool]$ok,[string]$name){if(!$ok){throw "ASSERTION_FAILED $name"};$script:checks++}
$utf8=[Text.UTF8Encoding]::new($false,$true)
function Bytes([string]$text,[bool]$bom=$false){
 [byte[]]$b=$utf8.GetBytes($text)
 if($bom){return ,([byte[]](@(239,187,191)+$b))}
 return ,$b
}
function EqualBytes([byte[]]$a,[byte[]]$b){return [Convert]::ToHexString($a) -ceq [Convert]::ToHexString($b)}
function Hash([byte[]]$a){return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($a))}
function Merge([byte[]]$original,[bool]$present=$true){New-PvhMssqlTlsConfigPlan -OriginalPresent $present -OriginalBytes $original}
function Deny([scriptblock]$action,[string]$name){
 $failed=$false
 try{$null=& $action}catch{$failed=$true;Check ($_.Exception.Message -cmatch '^PVH_TLS_CONFIG_[A-Z_]+$') ('redacted '+$name)}
 Check $failed $name
}
$desired=@('forceencryption = 1','tlscert = /var/opt/mssql/pvh-server.crt','tlskey = /var/opt/mssql/pvh-server.key','tlsprotocols = 1.2')
$expectedFragment="[network]"+[char]10+($desired -join [char]10)+[char]10
$empty=[byte[]]@()
$p=Merge $empty $false
Check (EqualBytes $p.CandidateBytes (Bytes $expectedFragment)) 'absent config deterministic'
Check (!$p.Receipt.OriginalPresent -and $null -eq $p.Receipt.OriginalSha256 -and $p.Receipt.OriginalLength -eq 0) 'absence distinct from empty file'
Check ($p.Receipt.CandidateSha256 -ceq (Hash $p.CandidateBytes) -and $p.Receipt.CandidateLength -eq $p.CandidateBytes.Length) 'candidate digest/length'
$r=Get-PvhMssqlTlsConfigRollback -Receipt $p.Receipt -OriginalPresent $false -OriginalBytes $empty -CurrentBytes $p.CandidateBytes
Check (!$r.Present -and $r.Bytes.Length -eq 0) 'rollback absent requests no file'
$p0=Merge $empty
Check ($p0.Receipt.OriginalPresent -and $p0.Receipt.OriginalSha256 -ceq (Hash $empty)) 'present-empty distinguished'
$r=Get-PvhMssqlTlsConfigRollback -Receipt $p0.Receipt -OriginalPresent $true -OriginalBytes $empty -CurrentBytes $p0.CandidateBytes
Check ($r.Present -and $r.Bytes.Length -eq 0) 'rollback present empty'
Deny {Merge (Bytes '# fictitious') $false} 'absent cannot include bytes'

$lf=[string][char]10;$crlf=[string]([char]13)+[char]10
$text="[network]$($crlf)# retained raw note$($crlf)forceencryption  =  0  $($crlf)tlscert = /synthetic/old.crt$($crlf)tlskey=/synthetic/old.key$($crlf)tlsprotocols = 1.0,1.1$($crlf)tcpport = 1433$($crlf)[telemetry]$($crlf)customerfeedback = false$($crlf)# literal UTF-8 café$($crlf)"
$original=Bytes $text $true
$expected=Bytes ($text.Replace('forceencryption  =  0  ','forceencryption  =  1  ').Replace('/synthetic/old.crt','/var/opt/mssql/pvh-server.crt').Replace('/synthetic/old.key','/var/opt/mssql/pvh-server.key').Replace('tlsprotocols = 1.0,1.1','tlsprotocols = 1.2')) $true
$p=Merge $original
Check (EqualBytes $p.CandidateBytes $expected) 'exact BOM CRLF comments spacing and unrelated bytes retained'
Check ($p.Receipt.OriginalSha256 -ceq (Hash $original) -and $p.Receipt.OriginalLength -eq $original.Length) 'original receipt exact'
Check ($p.Receipt.CandidateSha256 -ceq (Hash $expected)) 'candidate receipt exact'
Check ((@($p.Receipt.ChangedKeys) -join ',') -ceq 'forceencryption,tlscert,tlskey,tlsprotocols') 'exact four changed keys deterministic'
Check ((@($p.Receipt.AddedKeys)).Count -eq 0) 'no added keys'
$r=Get-PvhMssqlTlsConfigRollback -Receipt $p.Receipt -OriginalPresent $true -OriginalBytes $original -CurrentBytes $p.CandidateBytes
Check ($r.Present -and (EqualBytes $r.Bytes $original)) 'rollback byte exact BOM CRLF'
Check ((ConvertTo-Json $p.Receipt -Depth 4 -Compress) -cnotmatch 'synthetic|retained|customerfeedback|old\.crt|café') 'receipt contains no content'
$pAgain=Merge $original
Check ((EqualBytes $pAgain.CandidateBytes $p.CandidateBytes) -and ((ConvertTo-Json $pAgain.Receipt -Compress -Depth 4) -ceq (ConvertTo-Json $p.Receipt -Compress -Depth 4))) 'deterministic repeated plan'
$q=Merge $p.CandidateBytes
Check ((EqualBytes $q.CandidateBytes $p.CandidateBytes) -and @($q.Receipt.ChangedKeys).Count -eq 0 -and @($q.Receipt.AddedKeys).Count -eq 0) 'idempotent exact desired state'
$r2=Get-PvhMssqlTlsConfigRollback -Receipt $q.Receipt -OriginalPresent $true -OriginalBytes $p.CandidateBytes -CurrentBytes $q.CandidateBytes
Check (EqualBytes $r2.Bytes $p.CandidateBytes) 'no-op rollback exact'
$tampered=[byte[]]$p.CandidateBytes.Clone();$tampered[$tampered.Length-1]=32
Deny {Get-PvhMssqlTlsConfigRollback -Receipt $p.Receipt -OriginalPresent $true -OriginalBytes $original -CurrentBytes $tampered} 'current drift denies rollback'
$tamperedOriginal=[byte[]]$original.Clone();$tamperedOriginal[$tamperedOriginal.Length-1]=32
Deny {Get-PvhMssqlTlsConfigRollback -Receipt $p.Receipt -OriginalPresent $true -OriginalBytes $tamperedOriginal -CurrentBytes $p.CandidateBytes} 'original drift denies rollback'
Deny {Get-PvhMssqlTlsConfigRollback -Receipt $p.Receipt -OriginalPresent $false -OriginalBytes $empty -CurrentBytes $p.CandidateBytes} 'presence mismatch denies rollback'
foreach($field in @('OriginalSha256','CandidateSha256','OriginalLength','CandidateLength','Version')){
 $bad=$p.Receipt|ConvertTo-Json -Depth 4|ConvertFrom-Json
 $bad.$field='forged'
 Deny {Get-PvhMssqlTlsConfigRollback -Receipt $bad -OriginalPresent $true -OriginalBytes $original -CurrentBytes $p.CandidateBytes} ('receipt tampering '+$field)
}
$bad=$p.Receipt|ConvertTo-Json -Depth 4|ConvertFrom-Json
$bad|Add-Member -NotePropertyName Secret -NotePropertyValue 'synthetic not disclosed'
Deny {Get-PvhMssqlTlsConfigRollback -Receipt $bad -OriginalPresent $true -OriginalBytes $original -CurrentBytes $p.CandidateBytes} 'extra receipt member denied'
$bad=$p.Receipt|ConvertTo-Json -Depth 4|ConvertFrom-Json
$bad.ChangedKeys=@('other')
Deny {Get-PvhMssqlTlsConfigRollback -Receipt $bad -OriginalPresent $true -OriginalBytes $original -CurrentBytes $p.CandidateBytes} 'changed scope forged'

# Missing keys are inserted in existing exact [network] section.
$source="[network]$($lf)forceencryption=0$($lf)# note$($lf)[telemetry]$($lf)customerfeedback=false$($lf)"
$expected="[network]$($lf)forceencryption=1$($lf)# note$($lf)"+($desired[1..3] -join $lf)+$lf+"[telemetry]$($lf)customerfeedback=false$($lf)"
$p=Merge (Bytes $source)
Check (EqualBytes $p.CandidateBytes (Bytes $expected)) 'missing keys inserted before next section'
Check ((@($p.Receipt.AddedKeys)-join ',') -ceq 'tlscert,tlskey,tlsprotocols') 'added keys exact'
Check ((@($p.Receipt.ChangedKeys)-join ',') -ceq 'forceencryption') 'changed keys exact'
$source="[telemetry]$($crlf)customerfeedback=false"
$expected=$source+$crlf+($expectedFragment.Replace($lf,$crlf))
$p=Merge (Bytes $source)
Check (EqualBytes $p.CandidateBytes (Bytes $expected)) 'append absent network with preserved source bytes and CRLF'
Check ((@($p.Receipt.AddedKeys)-join ',') -ceq 'forceencryption,tlscert,tlskey,tlsprotocols') 'added new section exact'
$source="[network]$($lf)tcpport=1433"
$expected=$source+$lf+($desired -join $lf)+$lf
Check (EqualBytes (Merge (Bytes $source)).CandidateBytes (Bytes $expected)) 'existing network EOF no newline'
$source="# only a comment$($lf)"
Check (EqualBytes (Merge (Bytes $source)).CandidateBytes (Bytes ($source+$expectedFragment))) 'comment-only preserved'
# Safe grammar rejects any ambiguous syntax or duplicate section/key across the file.
$badTexts=@(
 "[network]$($lf)forceencryption=0$($lf)forceencryption=1$($lf)",
 "[network]$($lf)forceencryption=0$($lf)FORCEENCRYPTION=1$($lf)",
 "[network]$($lf)[network]$($lf)",
 "[network]$($lf)[Network]$($lf)",
 "[Network]$($lf)forceencryption=0$($lf)",
 "[network] # inline$($lf)forceencryption=0$($lf)",
 "[network$($lf)forceencryption=0$($lf)",
 "[network]$($lf)forceencryption:0$($lf)",
 "[network]$($lf)forceencryption=0 # ambiguous$($lf)",
 "[network]$($lf)tlskey=/synthetic/x;inline$($lf)",
 "[network]$($lf)tlsprotocols=$($lf)",
 "forceencryption=0$($lf)",
 "[network]$($lf)  continuation$($lf)",
 "[network]$($lf)a=1$($lf)A=2$($lf)",
 "[telemetry]$($lf)one=1$($lf)one=2$($lf)",
 "[telemetry]$($lf)[TELEMETRY]$($lf)",
 "[network]$($lf)ForceEncryption=0$($lf)",
 "[network]$($lf)tlskey = ""/synthetic/key""$($lf)",
 "[network]$($lf)tlskey = /synthetic/x\$($lf)",
 "[network]$($lf)forceencryption=0$($crlf)",
 ("[network]"+[char]13+"forceencryption=0"),
 ("[network]$($lf)tlskey=abc"+[char]0+"def$($lf)"),
 ("[network]$($lf)x="+[char]9+"value"+[char]1),
 "[network]$($lf)""tlskey""=x$($lf)",
 "[network]$($lf)tlskey = /synthetic/x$($lf)[network]$($lf)"
)
Check ($badTexts.Count -eq 25 -and @($badTexts|Where-Object {$_ -isnot [string]}).Count -eq 0) 'exact 25 complete synthetic strings'
$ordinal=0;foreach($b in $badTexts){$ordinal++;Deny {Merge (Bytes $b)} ('ambiguous config refused '+$ordinal)}
Deny {Merge ([byte[]]@(255,254,0,0))} 'UTF16/invalid UTF8 rejected'
Deny {Merge ([byte[]]@(192,175))} 'invalid UTF8 rejected'
Deny {Merge (Bytes ('#'+('a'*65536)))} 'bounded file size'
Write-Host "PURE_MSSQL_TLS_CONFIG_PASSED $script:checks"
