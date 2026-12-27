$ErrorActionPreference='Stop'
$module=Join-Path $PSScriptRoot 'PvhSqlHealthTrustFixture.RuntimeMetadataV3.psm1'
if(!(Test-Path -LiteralPath $module -PathType Leaf)){Write-Host 'RED_FEATURE_MISSING: PvhSqlHealthTrustFixture.RuntimeMetadataV3';exit 1}
Import-Module (Join-Path $PSScriptRoot 'PvhSqlHealthTrustFixture.Guards.psm1') -Force
Import-Module $module -Force
$script:n=0
function Check([bool]$ok,[string]$name){if(!$ok){throw "ASSERTION_FAILED $name"};$script:n++}
$command=Get-PvhSqlHealthCommand
$expected=[ordered]@{Test=@('CMD-SHELL',$command);Interval=15000000000L;Timeout=12000000000L;Retries=10;StartPeriod=90000000000L}
$json=ConvertTo-Json -InputObject $expected -Depth 4 -Compress
Check (Test-PvhSqlHealthRuntimeMetadata $json) 'observed exact JSON numeric duration and command'
$escaped=$json.Replace('>','\u003e').Replace('&','\u0026')
Check (Test-PvhSqlHealthRuntimeMetadata $escaped) 'Go JSON escaped shell decoded exactly'
$reorder=[ordered]@{};foreach($k in @($expected.Keys|Sort-Object -Descending)){$reorder[$k]=$expected[$k]}
Check (Test-PvhSqlHealthRuntimeMetadata (ConvertTo-Json -InputObject $reorder -Depth 4 -Compress)) 'object order not semantic'
function Reject-Mutation([scriptblock]$mutator,[string]$name){
 $actual=ConvertFrom-Json -InputObject $json -AsHashtable -Depth 8
 $null=& $mutator $actual
 Check (!(Test-PvhSqlHealthRuntimeMetadata (ConvertTo-Json -InputObject $actual -Depth 8 -Compress))) $name
}
Reject-Mutation {param($x)$x.Interval='15s'} 'Go duration string not accepted as JSON integer'
Reject-Mutation {param($x)$x.Timeout='12000000000'} 'numeric string rejected'
Reject-Mutation {param($x)$x.StartPeriod=91000000000L} 'duration changed'
Reject-Mutation {param($x)$x.Retries=9} 'retries changed'
Reject-Mutation {param($x)$x.Interval=15000000001L} 'interval changed'
Reject-Mutation {param($x)$x.Test=@('CMD',$command)} 'shell mode changed'
Reject-Mutation {param($x)$x.Test=@('CMD-SHELL',$command+' -C')} 'trust bypass appended'
Reject-Mutation {param($x)$x.Test=@('CMD-SHELL',$command.Replace('-N','-C'))} 'TLS bypass substituted'
Reject-Mutation {param($x)$x.Test=@('CMD-SHELL',$command.Replace('SELECT 1','SELECT 2'))} 'query changed'
Reject-Mutation {param($x)$x.Test=@('CMD-SHELL',$command+' -P fake')} 'password argv appended'
Reject-Mutation {param($x)$x.Test=@('CMD-SHELL',$command,'extra')} 'extra test argument'
Reject-Mutation {param($x)$x.Test=$null} 'null command'
Reject-Mutation {param($x)$x.StartInterval=$null} 'unobserved null field rejected'
Reject-Mutation {param($x)$x.StartInterval=0} 'unobserved numeric start interval rejected'
Reject-Mutation {param($x)$x.StartInterval=5000000000L} 'unobserved nonzero start interval rejected'
Reject-Mutation {param($x)$x.extra='fake'} 'unknown field'
Reject-Mutation {param($x)$null=$x.Remove('StartPeriod')} 'missing field'
Check (!(Test-PvhSqlHealthRuntimeMetadata ($json.Replace('"Retries":10','"Retries":10,"Retries":10')))) 'duplicate key'
Check (!(Test-PvhSqlHealthRuntimeMetadata ($json.Replace('"Retries":10','"Retries":10,"retries":10')))) 'case collision key'
Check (!(Test-PvhSqlHealthRuntimeMetadata ($json.Replace('"Interval":15000000000','"Interval":1.5e10')))) 'numeric alternate notation denied'
Check (!(Test-PvhSqlHealthRuntimeMetadata ($json+' {}'))) 'trailing JSON denied'
Check (!(Test-PvhSqlHealthRuntimeMetadata (' '*32769))) 'bounded JSON'
Check (!(Test-PvhSqlHealthRuntimeMetadata 'null')) 'null metadata'
foreach($status in @('created','exited')){
 Check ((Get-PvhSqlHealthCleanupAction $status $false $true $true $true $false) -ceq 'REMOVE_STOPPED_OWNED') 'ordinary removal without health semantic proof'
 Check ((Get-PvhSqlHealthCleanupAction $status $true $true $true $true $true) -ceq 'DENY') 'state contradiction'
}
Check ((Get-PvhSqlHealthCleanupAction 'running' $true $true $true $true $true) -ceq 'REMOVE_RUNNING_OWNED') 'running exact owned scope'
Check ((Get-PvhSqlHealthCleanupAction 'running' $true $true $true $true $false) -ceq 'DENY') 'running without network proof'
foreach($status in @('paused','dead','restarting','removing','unknown','CREATED')){
 Check ((Get-PvhSqlHealthCleanupAction $status $false $true $true $true $true) -ceq 'DENY') 'unobserved or noncanonical state denied'
}
foreach($f in @(@($false,$true,$true),@($true,$false,$true),@($true,$true,$false))){
 Check ((Get-PvhSqlHealthCleanupAction 'created' $false $f[0] $f[1] $f[2] $true) -ceq 'DENY') 'stopped basic ownership/mount/volume fence'
 Check ((Get-PvhSqlHealthCleanupAction 'running' $true $f[0] $f[1] $f[2] $true) -ceq 'DENY') 'running basic ownership/mount/volume fence'
}
Write-Host "PURE_SQL_HEALTH_RUNTIME_METADATA_V3_PASSED $script:n"
