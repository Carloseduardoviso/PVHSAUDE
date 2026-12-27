# Offline only; never loads the executable fixture runner or invokes Docker.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
Import-Module (Join-Path $PSScriptRoot 'PvhSqlBackupRestoreFixture.Guards.psm1') -Force
$passed=0; $count=0
function Check([string]$Name,[bool]$Ok){
    $script:count++
    if(!$Ok){throw "FAIL: $Name"}
    $script:passed++; Write-Output "PASS: $Name"
}
$run=[guid]'11111111-1111-4111-8111-111111111111'
$source=[guid]'22222222-2222-4222-8222-222222222222'
$dest=[guid]'33333333-3333-4333-8333-333333333333'
$p=New-PvhFixturePlan -Run $run -Source $source -Destination $dest
Check 'canonical endpoint and alternate SAN alias' ($p.Endpoint -ceq ($run.ToString('N')+'.fixture.invalid') -and $p.WrongEndpoint -ceq ('wrong-'+$run.ToString('N')+'.fixture.invalid'))
# RED telemetry and IPv6 topology completeness; selected fixed fields only.
$runnerForTopology=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Invoke-PvhSqlBackupRestoreFixture.ps1'))
$allowedLine=@($runnerForTopology -split '\r?\n'|Where-Object{$_.TrimStart().StartsWith('$allowed=@(')})
$endpointCodes=@('ENDPOINT_PLAN_HASH','ENDPOINT_IDS','ENDPOINT_ID_MISMATCH','ENDPOINT_HOST','ENDPOINT_ALIASES','ENDPOINT_IPV4','ENDPOINT_SUBNET','ENDPOINT_PREFIX','ENDPOINT_PRIVATE_NETWORK','ENDPOINT_MEMBERS','ENDPOINT_IPAM','ENDPOINT_RECORD','ENDPOINT_BINDING','ENDPOINT_BINDING_CHANGED','ENDPOINT_IPV6_NETWORK','ENDPOINT_IPV6_MEMBER','ENDPOINT_IPV6_GLOBAL','ENDPOINT_IPV6_PREFIX','ENDPOINT_IPV6_GATEWAY','ENDPOINT_IPV6_IPAM')
$jsonFields=@('IPv6Address','GlobalIPv6Address','GlobalIPv6PrefixLen','IPv6Gateway')
Check 'IPv6 fields use official explicit JSON serialization, not Go String rendering' (@($jsonFields|Where-Object{!$runnerForTopology.Contains(('{{json $v.'+$_+'}}'))}).Count -eq 0)
Check 'all fixed endpoint codes allowlisted exactly, never raw' ($allowedLine.Count -eq 1 -and @($endpointCodes|Where-Object{!$allowedLine[0].Contains("'$_'")}).Count -eq 0 -and $runnerForTopology.Contains('if($candidate -cin $allowed){$failureCode=$candidate}'))
Check 'IPv6 explicitly disabled and official member/global/configured IPv6 inspected' ($runnerForTopology.Contains('{{.EnableIPv6}}') -and $runnerForTopology.Contains('.GlobalIPv6Address') -and $runnerForTopology.Contains('.IPv6Address') -and $runnerForTopology.Contains('.GlobalIPv6PrefixLen') -and $runnerForTopology.Contains('.IPv6Gateway') -and $runnerForTopology.Contains('IPAMConfig'))
# RED exact endpoint binding. All addresses, IDs and identities below are synthetic.
Check 'deterministic short machine and client host separate from SAN' ($p.PSObject.Properties.Name -contains 'MachineHost' -and $p.PSObject.Properties.Name -contains 'ClientHost' -and $p.MachineHost -ceq ('pvh'+$p.Run.Substring(0,12)) -and $p.ClientHost -ceq ('pvc'+$p.Run.Substring(0,12)) -and $p.MachineHost.Length -eq 15 -and $p.ClientHost.Length -eq 15 -and $p.MachineHost -cne $p.Endpoint -and $p.ClientHost -cne $p.MachineHost)
$bindArgs=@{Plan=$p;PlanSha256=('A'*64);NetworkId=('a'*64);SqlId=('b'*64);ClientId=('c'*64);SqlHost=$p.MachineHost;ClientHost=$p.ClientHost;Subnet='172.30.10.0/24';Gateway='172.30.10.1';SqlIp='172.30.10.2';ClientIp='172.30.10.3';SqlPrefix=24;ClientPrefix=24;NetworkSqlCidr='172.30.10.2/24';NetworkClientCidr='172.30.10.3/24';SqlEndpointId=('d'*64);ClientEndpointId=('e'*64);NetworkSqlEndpointId=('d'*64);NetworkClientEndpointId=('e'*64);SqlNetworkId=('a'*64);ClientNetworkId=('a'*64);SqlGateway='""';ClientGateway='""';SqlAliases=@($p.Endpoint,$p.WrongEndpoint);ClientAliases=@($p.ClientHost);NetworkEnableIPv6="false";SqlGlobalIPv6='""';ClientGlobalIPv6='""';SqlMemberIPv6='""';ClientMemberIPv6='""';SqlGlobalIPv6Prefix="0";ClientGlobalIPv6Prefix="0";SqlIPv6Gateway='""';ClientIPv6Gateway='""';SqlIpamJson="null";ClientIpamJson="null"}
$binding=New-PvhFixtureEndpointBinding @bindArgs
Check 'internal endpoint gateway is official JSON empty, distinct from network IPAM gateway' ($binding.BindingSha256 -cmatch '^[A-F0-9]{64}$' -and $runnerForTopology.Contains('{{json $v.Gateway}}') -and $runnerForTopology.Contains('{{.Internal}}'))
$gatewayCodes=@('ENDPOINT_NETWORK_PREFIX','ENDPOINT_CONTAINER_PREFIX_SQL','ENDPOINT_CONTAINER_PREFIX_CLIENT','ENDPOINT_MEMBER_CIDR_SQL','ENDPOINT_MEMBER_CIDR_CLIENT','ENDPOINT_DEFAULT_GATEWAY_SQL','ENDPOINT_DEFAULT_GATEWAY_CLIENT')
Check 'prefix and internal gateway fixed field reasons allowlisted' (@($gatewayCodes|Where-Object{!$allowedLine[0].Contains("'$_'")}).Count -eq 0)
foreach($case in @(
    @{Field='Subnet';Value='172.30.10.0/32';Code='ENDPOINT_NETWORK_PREFIX'},
    @{Field='SqlPrefix';Value=0;Code='ENDPOINT_CONTAINER_PREFIX_SQL'},
    @{Field='SqlPrefix';Value=25;Code='ENDPOINT_CONTAINER_PREFIX_SQL'},
    @{Field='ClientPrefix';Value=0;Code='ENDPOINT_CONTAINER_PREFIX_CLIENT'},
    @{Field='ClientPrefix';Value=25;Code='ENDPOINT_CONTAINER_PREFIX_CLIENT'},
    @{Field='NetworkSqlCidr';Value='172.30.10.2/25';Code='ENDPOINT_MEMBER_CIDR_SQL'},
    @{Field='NetworkSqlCidr';Value='172.30.10.4/24';Code='ENDPOINT_MEMBER_CIDR_SQL'},
    @{Field='NetworkClientCidr';Value='172.30.10.3/25';Code='ENDPOINT_MEMBER_CIDR_CLIENT'},
    @{Field='NetworkClientCidr';Value='172.30.10.4/24';Code='ENDPOINT_MEMBER_CIDR_CLIENT'},
    @{Field='SqlGateway';Value='"172.30.10.1"';Code='ENDPOINT_DEFAULT_GATEWAY_SQL'},
    @{Field='SqlGateway';Value='"172.30.10.7"';Code='ENDPOINT_DEFAULT_GATEWAY_SQL'},
    @{Field='SqlGateway';Value='invalid IP';Code='ENDPOINT_DEFAULT_GATEWAY_SQL'},
    @{Field='SqlGateway';Value='null';Code='ENDPOINT_DEFAULT_GATEWAY_SQL'},
    @{Field='SqlGateway';Value='';Code='ENDPOINT_DEFAULT_GATEWAY_SQL'},
    @{Field='ClientGateway';Value='"172.30.10.1"';Code='ENDPOINT_DEFAULT_GATEWAY_CLIENT'},
    @{Field='ClientGateway';Value='"172.30.10.7"';Code='ENDPOINT_DEFAULT_GATEWAY_CLIENT'},
    @{Field='ClientGateway';Value='invalid IP';Code='ENDPOINT_DEFAULT_GATEWAY_CLIENT'},
    @{Field='ClientGateway';Value='null';Code='ENDPOINT_DEFAULT_GATEWAY_CLIENT'},
    @{Field='ClientGateway';Value='"" ';Code='ENDPOINT_DEFAULT_GATEWAY_CLIENT'}
)){
    $wrong=$bindArgs.Clone();$wrong[$case.Field]=$case.Value
    $reason='NONE';try{New-PvhFixtureEndpointBinding @wrong|Out-Null}catch{$reason=$_.Exception.Message}
    Check 'internal gateway and CIDR/prefix fail closed under exact fixed field reason' ($reason -ceq $case.Code)
}
Check 'only documented standalone explicit aliases accepted; no DNSNames fallback' ($binding.BindingSha256 -cmatch '^[A-F0-9]{64}$' -and !$runnerForTopology.Contains('.DNSNames'))
$aliasCodes=@('ENDPOINT_ALIAS_SQL','ENDPOINT_ALIAS_CLIENT')
Check 'fixed per-role alias failure codes allowlisted' (@($aliasCodes|Where-Object{!$allowedLine[0].Contains("'$_'")}).Count -eq 0)
$reordered=$bindArgs.Clone();$reordered.SqlAliases=@($p.WrongEndpoint,$p.Endpoint)
Check 'exact explicit aliases are order-independent' ((New-PvhFixtureEndpointBinding @reordered).BindingSha256 -ceq $binding.BindingSha256)
foreach($case in @(
    @{Field='SqlAliases';Value=@($p.Server,$p.Endpoint,$p.WrongEndpoint);Code='ENDPOINT_ALIAS_SQL'},
    @{Field='SqlAliases';Value=@($p.Endpoint);Code='ENDPOINT_ALIAS_SQL'},
    @{Field='SqlAliases';Value=@($p.Endpoint,$p.Endpoint);Code='ENDPOINT_ALIAS_SQL'},
    @{Field='SqlAliases';Value=@($p.Endpoint.ToUpperInvariant(),$p.WrongEndpoint);Code='ENDPOINT_ALIAS_SQL'},
    @{Field='SqlAliases';Value=@($p.Endpoint,'unknown-sensitive-sentinel');Code='ENDPOINT_ALIAS_SQL'},
    @{Field='SqlAliases';Value=@();Code='ENDPOINT_ALIAS_SQL'},
    @{Field='ClientAliases';Value=@($p.Client,$p.ClientHost);Code='ENDPOINT_ALIAS_CLIENT'},
    @{Field='ClientAliases';Value=@($p.ClientHost,$p.ClientHost);Code='ENDPOINT_ALIAS_CLIENT'},
    @{Field='ClientAliases';Value=@($p.ClientHost.ToUpperInvariant());Code='ENDPOINT_ALIAS_CLIENT'},
    @{Field='ClientAliases';Value=@('unknown-sensitive-sentinel');Code='ENDPOINT_ALIAS_CLIENT'},
    @{Field='ClientAliases';Value=@();Code='ENDPOINT_ALIAS_CLIENT'}
)){
    $wrong=$bindArgs.Clone();$wrong[$case.Field]=$case.Value
    $reason='NONE';try{New-PvhFixtureEndpointBinding @wrong|Out-Null}catch{$reason=$_.Exception.Message}
    Check 'alias failure fixed role only, no raw value' ($reason -ceq $case.Code)
}
Check 'exact binding retains expected SQL and client addresses internally' ($binding.SqlIp -ceq $bindArgs.SqlIp -and $binding.ClientIp -ceq $bindArgs.ClientIp -and $binding.Prefix -eq 24 -and $binding.BindingSha256 -cmatch '^[A-F0-9]{64}$')
$ipv6Empty=$bindArgs.Clone();$ipv6Empty.SqlIpamJson='{"IPv6Address":"","LinkLocalIPs":[],"IPv4Address":""}';$ipv6Empty.ClientIpamJson='{"IPv6Address":null,"LinkLocalIPs":null}'
Check 'explicit empty/null IPAM configuration is equivalent to documented absent config' ((New-PvhFixtureEndpointBinding @ipv6Empty).BindingSha256 -ceq $binding.BindingSha256)
$missingIpv6=$bindArgs.Clone();$missingIpv6.Remove('SqlMemberIPv6')
$ok=$false;try{New-PvhFixtureEndpointBinding @missingIpv6|Out-Null}catch{$ok=$true};Check 'missing observed IPv6 evidence refused' $ok
# Canonical JSON emptiness only. Do not treat a human-readable invalid address as absence.
foreach($case in @(
    @{Field='NetworkEnableIPv6';Value='true';Code='ENDPOINT_IPV6_NETWORK'},
    @{Field='NetworkEnableIPv6';Value='null';Code='ENDPOINT_IPV6_NETWORK'},
    @{Field='SqlMemberIPv6';Value='invalid Prefix';Code='ENDPOINT_IPV6_MEMBER'},
    @{Field='ClientMemberIPv6';Value='"" ';Code='ENDPOINT_IPV6_MEMBER'},
    @{Field='SqlMemberIPv6';Value='null';Code='ENDPOINT_IPV6_MEMBER'},
    @{Field='ClientMemberIPv6';Value='"fe80::1"';Code='ENDPOINT_IPV6_MEMBER'},
    @{Field='SqlGlobalIPv6';Value='invalid IP';Code='ENDPOINT_IPV6_GLOBAL'},
    @{Field='ClientGlobalIPv6';Value='';Code='ENDPOINT_IPV6_GLOBAL'},
    @{Field='SqlGlobalIPv6';Value='null';Code='ENDPOINT_IPV6_GLOBAL'},
    @{Field='ClientGlobalIPv6';Value='"fd00::1"';Code='ENDPOINT_IPV6_GLOBAL'},
    @{Field='SqlGlobalIPv6Prefix';Value='"0"';Code='ENDPOINT_IPV6_PREFIX'},
    @{Field='ClientGlobalIPv6Prefix';Value='null';Code='ENDPOINT_IPV6_PREFIX'},
    @{Field='SqlGlobalIPv6Prefix';Value='64';Code='ENDPOINT_IPV6_PREFIX'},
    @{Field='SqlIPv6Gateway';Value='invalid IP';Code='ENDPOINT_IPV6_GATEWAY'},
    @{Field='ClientIPv6Gateway';Value='null';Code='ENDPOINT_IPV6_GATEWAY'},
    @{Field='SqlIPv6Gateway';Value='"fe80::1"';Code='ENDPOINT_IPV6_GATEWAY'},
    @{Field='SqlIpamJson';Value='{"IPv6Address":"fd00::2"}';Code='ENDPOINT_IPV6_IPAM'},
    @{Field='ClientIpamJson';Value='{"LinkLocalIPs":["fe80::2"]}';Code='ENDPOINT_IPV6_IPAM'},
    @{Field='SqlIpamJson';Value='{"IPv6Address":"fd00::9","IPv6Address":""}';Code='ENDPOINT_IPV6_IPAM'},
    @{Field='ClientIpamJson';Value='{"private-field-sentinel":"secret-sentinel"}';Code='ENDPOINT_IPV6_IPAM'}
)){
    $changed=$bindArgs.Clone();$changed[$case.Field]=$case.Value
    $reason='NONE';try{New-PvhFixtureEndpointBinding @changed|Out-Null}catch{$reason=$_.Exception.Message}
    Check 'reject malformed or real IPv6 by fixed field code only' ($reason -ceq $case.Code)
}
Check 'binding replay digest deterministic' ((New-PvhFixtureEndpointBinding @bindArgs).BindingSha256 -ceq $binding.BindingSha256)
$changed=$bindArgs.Clone();$changed.ClientIp='172.30.10.4';$changed.NetworkClientCidr='172.30.10.4/24'
Check 'changed owned address changes binding digest' ((New-PvhFixtureEndpointBinding @changed).BindingSha256 -cne $binding.BindingSha256)
$changed=$bindArgs.Clone();$changed.PlanSha256=('B'*64)
Check 'binding digest tied to plan digest' ((New-PvhFixtureEndpointBinding @changed).BindingSha256 -cne $binding.BindingSha256)
$changed=$bindArgs.Clone();$changed.SqlEndpointId=('f'*64);$changed.NetworkSqlEndpointId=('f'*64)
Check 'binding digest tied to exact network endpoint ID' ((New-PvhFixtureEndpointBinding @changed).BindingSha256 -cne $binding.BindingSha256)
foreach($bad in @(
    @{SqlIp='172.030.10.2'},@{SqlIp='127.0.0.1'},@{SqlIp='8.8.8.8'},@{SqlIp='172.30.10.0'},@{SqlIp='172.30.10.255'},
    @{SqlIp='172.30.10.1'},@{ClientIp='172.30.10.2'},@{ClientIp='172.30.11.3'},@{SqlPrefix=25},@{ClientPrefix=25},
    @{Subnet='172.30.10.1/24'},@{Subnet='8.8.8.0/24'},@{Subnet='172.30.10.0/32'},@{Gateway='172.30.10.0'},
    @{NetworkSqlCidr='172.30.10.4/24'},@{NetworkClientCidr='172.30.10.3/25'},@{SqlHost=$p.Endpoint},@{ClientHost=$p.MachineHost},
    @{SqlId=('c'*64)},@{NetworkId=('0'*64)},@{ClientId='short'},@{PlanSha256=('0'*64)},
    @{SqlEndpointId=('0'*64)},@{ClientEndpointId=('d'*64)},@{NetworkSqlEndpointId=('f'*64)},@{NetworkClientEndpointId=('f'*64)},
    @{SqlNetworkId=('b'*64)},@{ClientNetworkId=('b'*64)},@{SqlGateway='172.30.10.9'},@{ClientGateway='172.30.10.9'},
    @{SqlAliases=@($p.Server,$p.Endpoint)},@{SqlAliases=@($p.Server,$p.Endpoint,$p.WrongEndpoint,'foreign.invalid')},
    @{SqlAliases=@($p.Server,$p.Endpoint.ToUpperInvariant(),$p.WrongEndpoint)},@{SqlAliases=@($p.Server,$p.Endpoint,$p.Endpoint)},
    @{ClientAliases=@($p.Client,'foreign.invalid')},@{ClientAliases=@($p.Client)},
    @{NetworkEnableIPv6="true"},@{NetworkEnableIPv6=""},@{NetworkEnableIPv6="False"},@{SqlGlobalIPv6="::1"},@{ClientGlobalIPv6="fd00::2"},@{SqlMemberIPv6="fe80::1"},@{ClientMemberIPv6="fe80::2"},@{SqlGlobalIPv6Prefix="64"},@{ClientGlobalIPv6Prefix="64"},@{SqlIPv6Gateway="fe80::1"},@{ClientIPv6Gateway="fe80::2"},@{SqlGlobalIPv6=" "},@{ClientMemberIPv6=" "},@{SqlIpamJson='{"IPv6Address":"fd00::2"}'},@{ClientIpamJson='{"LinkLocalIPs":["fe80::2"]}'},@{SqlIpamJson='{"Unknown":"x"}'},@{SqlIpamJson=""},@{ClientIpamJson="invalid"},@{ClientIpamJson='{"IPv6Address":" "}'},@{ClientIpamJson='{"LinkLocalIPs":["169.254.1.2"]}'}
)){
    $arg=$bindArgs.Clone();foreach($key in $bad.Keys){$arg[$key]=$bad[$key]}
    $ok=$false;try{New-PvhFixtureEndpointBinding @arg|Out-Null}catch{$ok=$true};Check 'reject invalid owned endpoint binding' $ok
}
Check 'canonical database identities' ($p.Source -ceq ('PVHBackupSrc_'+$source.ToString('N')) -and $p.Destination -ceq ('PVHBackupDst_'+$dest.ToString('N')))
Check 'exclusive fixed backup path' ($p.Backup -ceq ('/var/opt/mssql/backup/pvh-fixture-'+$run.ToString('N')+'.bak'))
Check 'distinct physical file paths' (@($p.SourceData,$p.SourceLog,$p.DestinationData,$p.DestinationLog|Sort-Object -Unique).Count -eq 4)
foreach($bad in @([guid]::Empty,$run,$source)){
    $ok=$false; try{New-PvhFixturePlan -Run $run -Source $source -Destination $bad|Out-Null}catch{$ok=$true};Check 'reject non-distinct target' $ok
}
Check 'canonical immutable image id' (Test-PvhFixtureImageId ('sha256:'+('a'*64)))
foreach($bad in @('2022-latest',('sha256:'+('A'*64)),('sha256:'+('0'*64)),'sha256:a',('sha256:'+('a'*64)+'x'))){
    Check 'reject noncanonical image id' (!(Test-PvhFixtureImageId $bad))
}
Check 'local Docker named pipe only' (Test-PvhFixtureEngineEndpoint 'desktop-linux' 'npipe:////./pipe/dockerDesktopLinuxEngine' '' '')
foreach($e in @('ssh://host','tcp://127.0.0.1:2375','npipe:////./pipe/docker_engine','')){
    Check 'reject other endpoint' (!(Test-PvhFixtureEngineEndpoint 'desktop-linux' $e '' ''))
}
Check 'reject alternate context' (!(Test-PvhFixtureEngineEndpoint 'default' 'npipe:////./pipe/dockerDesktopLinuxEngine' '' ''))
Check 'reject env context/host override' (!(Test-PvhFixtureEngineEndpoint 'desktop-linux' 'npipe:////./pipe/dockerDesktopLinuxEngine' 'tcp://x' '') -and !(Test-PvhFixtureEngineEndpoint 'desktop-linux' 'npipe:////./pipe/dockerDesktopLinuxEngine' '' 'default'))
Check 'strict certificate failure classification' ((Get-PvhFixtureTlsResult 1 'SSL Provider: certificate verify failed:self-signed certificate') -eq 'CERTIFICATE_REJECTED_CA')
Check 'wrong certificate name classification' ((Get-PvhFixtureTlsResult 1 'SSL Provider: certificate verify failed:hostname mismatch') -eq 'CERTIFICATE_REJECTED_NAME')
Check 'generic certificate failure is not classified as CA or SAN' ((Get-PvhFixtureTlsResult 1 'certificate verify failed') -eq 'OTHER_FAILURE')
Check 'timeout not accepted as certificate negative' ((Get-PvhFixtureTlsResult 1 'Login timeout expired') -eq 'STARTUP_ONLY')
Check 'network not accepted as cert negative' ((Get-PvhFixtureTlsResult 1 'TCP Provider: Error code 0x274D') -eq 'STARTUP_ONLY')
Check 'auth failure not retryable' ((Get-PvhFixtureTlsResult 1 'Login failed for user') -eq 'OTHER_FAILURE')
Check 'uncertain mixed failure denied' ((Get-PvhFixtureTlsResult 1 'certificate verify failed; Login failed for user') -eq 'OTHER_FAILURE')
Check 'explicit positive only' ((Get-PvhFixtureTlsResult 0 'PVH_FIXTURE_TLS_OK') -eq 'ACCEPTED' -and (Get-PvhFixtureTlsResult 0 'unexpected') -eq 'OTHER_FAILURE')
$header=@('BackupName|DatabaseName|BackupType|Position|HasBackupChecksums|IsCopyOnly|BackupSetGUID|FamilyGUID','----------|------------|----------|--------|------------------|----------|-------------|----------',('fixture|'+$p.Source+'|1|1|1|1|aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa|bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb'))
$h=Read-PvhFixtureHeader $header $p
Check 'exact header source checksum and copy-only' ($h.BackupSetGuid -ceq 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa')
foreach($bad in @($header[2].Replace($p.Source,'PVHSAUDE'),$header[2].Replace('|1|1|1|1|','|1|1|0|1|'),$header[2].Replace('|1|1|1|1|','|1|1|1|0|'))){
    $ok=$false; try{Read-PvhFixtureHeader @($header[0],$header[1],$bad) $p|Out-Null}catch{$ok=$true};Check 'reject header mismatch' $ok
}
$files=@('LogicalName|PhysicalName|Type|IsPresent','-----------|------------|----|---------',('pvh_fixture_data|'+$p.SourceData+'|D|1'),('pvh_fixture_log|'+$p.SourceLog+'|L|1'))
Check 'exact two logical and physical files' (Read-PvhFixtureFileList $files $p)
$ok=$false;try{Read-PvhFixtureFileList @($files[0],$files[1],$files[2],$files[3],$files[3]) $p|Out-Null}catch{$ok=$true};Check 'reject duplicate filelist' $ok
$ok=$false;try{Read-PvhFixtureFileList @($files[0],$files[1],$files[2],$files[3].Replace($p.SourceLog,$p.DestinationLog)) $p|Out-Null}catch{$ok=$true};Check 'reject filelist path mismatch' $ok
$receipt=Read-PvhFixtureArtifact @('PVH_ARTIFACT|'+('a'*64)+'|123456')
Check 'canonical artifact digest bytes' ($receipt.Hash -ceq ('A'*64) -and $receipt.Bytes -eq 123456)
foreach($bad in @(('PVH_ARTIFACT|'+('0'*64)+'|123'),('PVH_ARTIFACT|'+('a'*64)+'|0'),('PVH_ARTIFACT|'+('a'*64)+'|17179869185'),'unexpected')){
    $ok=$false; try{Read-PvhFixtureArtifact @($bad)|Out-Null}catch{$ok=$true};Check 'reject invalid artifact' $ok
}
# Regression: inspect the source SQL here-string as syntax, never run it.
$scriptPath=Join-Path $PSScriptRoot 'Invoke-PvhSqlBackupRestoreFixture.ps1'
$parseErrors=@()
$ast=[Management.Automation.Language.Parser]::ParseFile($scriptPath,[ref]$null,[ref]$parseErrors)
Check 'executable parses' ($parseErrors.Count -eq 0)
$sourceAssignment=@($ast.FindAll({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -ceq '$sourceSql'},$true))
Check 'exact single source SQL assignment' ($sourceAssignment.Count -eq 1)
$sourceText=$sourceAssignment[0].Right.Extent.Text.Replace("`r`n","`n")
$expectedSource='CREATE DATABASE [$($plan.Source)] ON PRIMARY (NAME=N''pvh_fixture_data'', FILENAME=N''$($plan.SourceData)'') LOG ON (NAME=N''pvh_fixture_log'', FILENAME=N''$($plan.SourceLog)'');'
Check 'source creates exact GUID database and physical files' ($sourceText.Contains($expectedSource))
Check 'source create is isolated batch followed by success marker' ($sourceText.Contains("GO`n"+$expectedSource+"`nGO`nSELECT 'SOURCE_CREATED';"))
Check 'no stray numeric source statement' ($sourceText -cnotmatch '(?m)^\s*[0-9]+\s*$')
$scriptBody=[IO.File]::ReadAllText($scriptPath)
$cleanupExpected='try{Assert-Network;Assert-Container $item[0] $item[1] $item[2];$null=D @(''rm'',''-f'',$item[0]);Assert-Removed ''container'' $item[0]}'
Check 'forced removal only exact checked owned ID' ($scriptBody.Contains($cleanupExpected) -and [regex]::Matches($scriptBody,"'rm','-f'").Count -eq 1)
Check 'ambiguous acquisition prevents cleanup claim' ($scriptBody.Contains('if($acquisitionAmbiguous){$clean=$false}'))
Check 'partial or failed cleanup cannot report success' ($scriptBody.Contains('if($succeeded -and $clean -and $receipts.Count -eq 6)'))
$expectedVolumeTemplate='{{if index .Config "Volumes"}}{{len (index .Config "Volumes")}}{{else}}0{{end}}'
Check 'absent Config.Volumes handled without losing strict zero requirement' ($scriptBody.Contains($expectedVolumeTemplate) -and $scriptBody.Contains('$image -cne "$SqlImageId|linux|amd64|0"') -and !$scriptBody.Contains('{{len .Config.Volumes}}'))
Check 'blocked CPU category without relaxed threshold' ($scriptBody.Contains('if($cpu -ge 80){throw ''CPU_HIGH''}'))
Check 'blocked RAM category without relaxed threshold' ($scriptBody.Contains('if($mem -lt 8388608){throw ''RAM_LOW''}'))
Check 'blocked disk category without relaxed threshold' ($scriptBody.Contains('if($disk -lt 10GB){throw ''DISK_LOW''}'))
Check 'blocked action category without relaxed threshold' ($scriptBody.Contains('if($actions -ne 0){throw ''ACTION_PRESENT''}'))
$hostOptional='{{if index .HostConfig "Privileged"}}true{{else}}false{{end}}|{{if index .HostConfig "PublishAllPorts"}}true{{else}}false{{end}}|{{if index .HostConfig "Binds"}}{{len (index .HostConfig "Binds")}}{{else}}0{{end}}|{{if index .HostConfig "PortBindings"}}{{len (index .HostConfig "PortBindings")}}{{else}}0{{end}}'
Check 'optional HostConfig fields safely parsed while exact safety checks retained' ($scriptBody.Contains($hostOptional) -and !$scriptBody.Contains('{{len .HostConfig.Binds}}') -and $scriptBody.Contains('|false|false|0|0|$memory|$cpu'))
Check 'unknown acquisition prevents dependent resource deletion' ($scriptBody.Contains('$containersGone=-not $acquisitionAmbiguous'))
Check 'failed container deletion preserves network and volume' ($scriptBody.Contains('catch{$clean=$false;$containersGone=$false}') -and $scriptBody.Contains('if($volumeCreated -and $containersGone)') -and $scriptBody.Contains('if($networkId -and $containersGone)'))
# Pure aggregate telemetry, fictitious identity/start only. Never run fixture.
function New-TestIdleWorker([string]$category,[long]$start,[double]$cpu=0){[pscustomobject]@{Category=$category;Start=$start;CPU=$cpu}}
$a=@{'fiction-old'=(New-TestIdleWorker 'NODEMODE' 101);'fiction-stable'=(New-TestIdleWorker 'VBCS' 102)}
$b=@{'fiction-new'=(New-TestIdleWorker 'NODEMODE' 103);'fiction-stable'=(New-TestIdleWorker 'VBCS' 102);'fiction-added'=(New-TestIdleWorker 'VBCS' 104)}
$delta=Get-PvhFixtureIdleDelta $a $b 7 'ACQUIRE_COPY'
Check 'fixed ordinal and checkpoint' ($delta.GuardOrdinal -eq 7 -and $delta.Checkpoint -ceq 'ACQUIRE_COPY')
Check 'count change categorizes new and removed NODEMODE' ($delta.NODEMODE.Before -eq 1 -and $delta.NODEMODE.After -eq 1 -and $delta.NODEMODE.Added -eq 1 -and $delta.NODEMODE.Removed -eq 1)
Check 'count change categorizes VBCS addition' ($delta.VBCS.Before -eq 1 -and $delta.VBCS.After -eq 2 -and $delta.VBCS.Added -eq 1 -and $delta.VBCS.Removed -eq 0)
$json=$delta|ConvertTo-Json -Compress
Check 'telemetry excludes identities, timestamps and CPU' ($json -cnotmatch 'fiction|101|102|103|104|Start|CPU|PID|Path|CommandLine')
Check 'top-level telemetry exact allowlist' ((@($delta.PSObject.Properties.Name) -join '|') -ceq 'GuardOrdinal|Checkpoint|NODEMODE|VBCS')
Check 'category telemetry exact allowlist' ((@($delta.NODEMODE.PSObject.Properties.Name) -join '|') -ceq 'Before|After|Added|Removed')
$stable=Get-PvhFixtureIdleDelta $a $a 1 'ACQUIRE_NETWORK'
Check 'stable identities have no change' ($stable.NODEMODE.Added -eq 0 -and $stable.NODEMODE.Removed -eq 0 -and $stable.VBCS.Added -eq 0 -and $stable.VBCS.Removed -eq 0)
$empty=Get-PvhFixtureIdleDelta @{} @{} 1 'ACQUIRE_VOLUME'
Check 'empty maps remain zero' ($empty.NODEMODE.Before -eq 0 -and $empty.VBCS.After -eq 0)
$reused=Get-PvhFixtureIdleDelta @{'same'=(New-TestIdleWorker 'NODEMODE' 100)} @{'same'=(New-TestIdleWorker 'NODEMODE' 200)} 8 'ACQUIRE_SQL'
Check 'reused identity with changed start counts as add and removal' ($reused.NODEMODE.Added -eq 1 -and $reused.NODEMODE.Removed -eq 1)
foreach($point in @('OTHER','arbitrary host command')){
    $ok=$false;try{Get-PvhFixtureIdleDelta $a $b 1 $point|Out-Null}catch{$ok=$true};Check 'reject nonfixed checkpoint' $ok
}
$ok=$false;try{Get-PvhFixtureIdleDelta $a $b 0 'ACQUIRE_CLIENT'|Out-Null}catch{$ok=$true};Check 'reject invalid ordinal' $ok
$ok=$false;try{Get-PvhFixtureIdleDelta @{'bad'=(New-TestIdleWorker 'UNVERIFIED' 1)} @{} 1 'ACQUIRE_CLIENT'|Out-Null}catch{$ok=$true};Check 'reject unknown process category' $ok
$guardAst=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Assert-Idle'},$true))
Check 'unchanged exact Assert-Idle body exists' ($guardAst.Count -eq 1 -and $guardAst[0].Extent.Text.Contains('if($a.Workers.Count -ne $b.Workers.Count){throw ''IDLE_SET_CHANGED''}') -and $guardAst[0].Extent.Text.Contains('throw ''IDLE_CHANGED''') -and $guardAst[0].Extent.Text.Contains('$diff -gt 0.1'))
. ([scriptblock]::Create($guardAst[0].Extent.Text))
foreach($case in @(
    @{Before=$a;After=$b;Reason='IDLE_SET_CHANGED'},
    @{Before=@{'same'=(New-TestIdleWorker 'NODEMODE' 100)};After=@{'same'=(New-TestIdleWorker 'NODEMODE' 200)};Reason='IDLE_CHANGED'},
    @{Before=@{'same'=(New-TestIdleWorker 'NODEMODE' 100 0)};After=@{'same'=(New-TestIdleWorker 'NODEMODE' 100 0.2)};Reason='IDLE_BUSY'}
)){
    $actual='';try{Assert-Idle ([pscustomobject]@{Workers=$case.Before}) ([pscustomobject]@{Workers=$case.After})}catch{$actual=$_.Exception.Message}
    Check 'original guard reason unchanged' ($actual -ceq $case.Reason)
}
Check 'diagnostic wrapper continues fail-closed throw and fixed samples' ($scriptBody.Contains('try{Assert-Idle $a $b}catch{Record-IdleFailure $a $b $Checkpoint;throw}') -and $scriptBody.Contains('try{Assert-Idle $b $c}catch{Record-IdleFailure $b $c $Checkpoint;throw}') -and $scriptBody.Contains('Start-Sleep -Seconds 2'))
Check 'blocked result exposes diagnostic only' ($scriptBody.Contains('FailureCode=$failureCode;IdleDiagnostic=$idleDiagnostic;FirstGuard=$firstGuard') -and $scriptBody.Contains('OperationalBackupVerified=$false;CanOperate=$false'))
# RED: exact Microsoft documented Linux ODBC certificate name error.
# https://learn.microsoft.com/en-us/sql/connect/odbc/connection-troubleshooting?view=sql-server-ver17
$officialName='Sqlcmd: Error: Microsoft ODBC Driver 18 for SQL Server : SSL Provider: [error:0A000086:SSL routines::certificate verify failed:subject name does not match host name].'
Check 'same-line second generic certificate failure is ambiguous' ((Get-PvhFixtureTlsResult 1 ($officialName+'; SSL Provider: certificate verify failed')) -ceq 'OTHER_FAILURE')
Check 'vendor hostname phrase suffix spoof is rejected' ((Get-PvhFixtureTlsResult 1 ($officialName.Replace('host name','host nameXYZ'))) -ceq 'OTHER_FAILURE')
Check 'multiple certificate failures remain conservatively ambiguous' ((Get-PvhFixtureTlsResult 1 ($officialName+"; "+$officialName)) -ceq 'OTHER_FAILURE')
Check 'documented Linux ODBC name mismatch is explicit SAN negative' ((Get-PvhFixtureTlsResult 1 $officialName) -ceq 'CERTIFICATE_REJECTED_NAME')
Check 'documented phrase requires nonzero exit' ((Get-PvhFixtureTlsResult 0 $officialName) -ceq 'OTHER_FAILURE')
Check 'bare words without certificate verification context not proof' ((Get-PvhFixtureTlsResult 1 'subject name does not match host name|synthetic-host-sentinel|PVH_FIXTURE_IDENTITY_MACHINE|172\.30\.10\.[0-9]+') -ceq 'OTHER_FAILURE')
Check 'mixed name and auth refused' ((Get-PvhFixtureTlsResult 1 ($officialName+" trainer Login failed for user")) -ceq 'OTHER_FAILURE')
Check 'mixed name and CA refused' ((Get-PvhFixtureTlsResult 1 ($officialName+" self-signed certificate")) -ceq 'OTHER_FAILURE')
Check 'mixed name and timeout refused' ((Get-PvhFixtureTlsResult 1 ($officialName+" Login timeout expired")) -ceq 'OTHER_FAILURE')
Check 'mixed name and exact positive marker refused' ((Get-PvhFixtureTlsResult 1 ($officialName+"`nPVH_FIXTURE_TLS_OK")) -ceq 'OTHER_FAILURE')
Check 'mixed name and unclassified certificate line refused' ((Get-PvhFixtureTlsResult 1 ($officialName+"`nSSL Provider: certificate verify failed")) -ceq 'OTHER_FAILURE')
Check 'legacy name and timeout mixed refused' ((Get-PvhFixtureTlsResult 1 'hostname mismatch; Login timeout expired') -ceq 'OTHER_FAILURE')
Check 'mixed CA and name refused regardless order' ((Get-PvhFixtureTlsResult 1 'self-signed certificate; hostname mismatch') -ceq 'OTHER_FAILURE')
Check 'wrong SAN accepted marker is not negative' ((Get-PvhFixtureTlsResult 0 'PVH_FIXTURE_TLS_OK') -ceq 'ACCEPTED')
Check 'accepted marker with unclassified text is not positive' ((Get-PvhFixtureTlsResult 0 "PVH_FIXTURE_TLS_OK`nunexpected") -ceq 'OTHER_FAILURE')
Check 'generic certificate rejection cannot prove SAN' ((Get-PvhFixtureTlsResult 1 'certificate verify failed') -ceq 'OTHER_FAILURE')
Check 'generic timeout not name/CA proof' ((Get-PvhFixtureTlsResult 1 'Login timeout expired') -ceq 'STARTUP_ONLY')
Check 'generic auth not name/CA proof' ((Get-PvhFixtureTlsResult 1 'Login failed for user') -ceq 'OTHER_FAILURE')
$tls=Get-PvhFixtureTlsDiagnostic 'TLS_WRONG_SAN' 1 ($officialName+' fixture-secret-sentinel C:\fiction\key.pem')
Check 'diagnostic fixed phase exit and category' ($tls.Phase -ceq 'TLS_WRONG_SAN' -and $tls.ExitCode -eq 1 -and $tls.Category -ceq 'CERTIFICATE_REJECTED_NAME' -and $tls.HasOfficialName -eq $true)
Check 'diagnostic exact keys' ((@($tls.PSObject.Properties.Name) -join '|') -ceq 'Phase|ExitCode|Category|HasOfficialName|HasLegacyName|HasCa|HasAuth|HasTimeout|HasPositiveMarker|HasExactMarker|HasGenericCertificate|HasUnclassifiedCertificateLine')
$tlsJson=$tls|ConvertTo-Json -Compress
Check 'diagnostic bounded and no raw text' ([Text.Encoding]::UTF8.GetByteCount($tlsJson) -lt 512 -and $tlsJson -cnotmatch 'fixture-secret-sentinel|fiction|key\.pem|subject name does not match host name|synthetic-host-sentinel|PVH_FIXTURE_IDENTITY_MACHINE|172\.30\.10\.[0-9]+')
$telemetryMixed=Get-PvhFixtureTlsDiagnostic 'TLS_WRONG_SAN' 1 ($officialName+' Login failed for user')
Check 'diagnostic exposes only mixed failure booleans' ($telemetryMixed.Category -ceq 'OTHER_FAILURE' -and $telemetryMixed.HasOfficialName -eq $true -and $telemetryMixed.HasAuth -eq $true)
$telemetryAccepted=Get-PvhFixtureTlsDiagnostic 'TLS_WRONG_SAN' 0 'PVH_FIXTURE_TLS_OK'
Check 'accepted wrong host marker diagnosable but not negative' ($telemetryAccepted.Category -ceq 'ACCEPTED' -and $telemetryAccepted.HasPositiveMarker -eq $true -and $telemetryAccepted.HasExactMarker -eq $true)
$ok=$false;try{Get-PvhFixtureTlsDiagnostic 'arbitrary' 1 $officialName|Out-Null}catch{$ok=$true};Check 'reject nonfixed TLS phase' $ok
# RED: separate positive non-writing TLS login and exact SQL instance proof.
$loginAst=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -ceq '$tlsLoginBatch'},$true))
Check 'separate positive TLS login fixed SELECT only' ($loginAst.Count -eq 1 -and $loginAst[0].Right.Extent.Text -ceq '"SET NOCOUNT ON; SELECT ''PVH_FIXTURE_TLS_OK'';"')
$identityAst=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -ceq '$identityBatch'},$true))
Check 'separate identity SQL batch exists exactly once' ($identityAst.Count -eq 1)
$identityText=$identityAst[0].Right.Extent.Text
Check 'identity rejects NULL database and exact master mismatch' ($identityText.Contains('DB_NAME() IS NULL') -and $identityText.Contains("N'master'") -and $identityText.Contains("THROW 51001,'PVH_FIXTURE_IDENTITY_DB',1;"))
Check 'identity rejects NULL and wrong SQL major version' ($identityText.Contains("SERVERPROPERTY('ProductMajorVersion')") -and $identityText.Contains('IS NULL') -and $identityText.Contains('<>16') -and $identityText.Contains("THROW 51002,'PVH_FIXTURE_IDENTITY_VERSION',1;"))
Check 'SQL MachineName is not the endpoint identity authority' (!$identityText.Contains("SERVERPROPERTY('MachineName')") -and !$identityText.Contains('THROW 51003'))
Check 'identity exact SQL master length rejects trailing-space padding' ($identityText.Contains("DATALENGTH(DB_NAME())<>DATALENGTH(N'master')"))
Check 'SQL exact endpoint address lengths reject trailing-space padding' ($identityText.Contains('DATALENGTH(@localIp)') -and $identityText.Contains('DATALENGTH(@clientIp)'))
Check 'TLS positive must use stdout marker and empty stderr' ($scriptBody.Contains("Test-PvhFixturePositiveMarker `$r.Code `$r.Output `$r.Error 'PVH_FIXTURE_TLS_OK'"))
Check 'identity positive must use stdout marker and empty stderr' ($scriptBody.Contains("Test-PvhFixturePositiveMarker `$r.Code `$r.Output `$r.Error 'PVH_FIXTURE_IDENTITY_OK'"))
foreach($marker in @('PVH_FIXTURE_TLS_OK','PVH_FIXTURE_IDENTITY_OK')){
    Check 'exact stdout marker and whitespace stderr accepted' (Test-PvhFixturePositiveMarker 0 $marker " `r`n" $marker)
    Check 'stderr-only marker refused' (!(Test-PvhFixturePositiveMarker 0 '' $marker $marker))
    Check 'mixed stdout marker and stderr text refused' (!(Test-PvhFixturePositiveMarker 0 $marker 'unclassified synthetic error' $marker))
    Check 'duplicate stdout and stderr markers refused' (!(Test-PvhFixturePositiveMarker 0 $marker $marker $marker))
    Check 'nonzero exit marker refused' (!(Test-PvhFixturePositiveMarker 1 $marker '' $marker))
    Check 'extra stdout text refused' (!(Test-PvhFixturePositiveMarker 0 ($marker+"`nextra") '' $marker))
}
Check 'arbitrary marker cannot authorize positive evidence' (!(Test-PvhFixturePositiveMarker 0 'arbitrary' '' 'arbitrary'))
Check 'SQL network identity requires exact transport and auth' ($identityText.Contains("CONNECTIONPROPERTY('net_transport')") -and $identityText.Contains("N'TCP'") -and $identityText.Contains("CONNECTIONPROPERTY('auth_scheme')") -and $identityText.Contains("N'SQL'"))
Check 'SQL endpoints bound to own exact server and client addresses' ($identityText.Contains("CONNECTIONPROPERTY('local_net_address')") -and $identityText.Contains("CONNECTIONPROPERTY('client_net_address')") -and $identityText.Contains('$($endpointBinding.SqlIp)') -and $identityText.Contains('$($endpointBinding.ClientIp)'))
Check 'SQL identity exact TCP1433 and encrypted own session' ($identityText.Contains("CONNECTIONPROPERTY('local_tcp_port')") -and $identityText.Contains('1433') -and $identityText.Contains('sys.dm_exec_connections') -and $identityText.Contains('session_id=@@SPID') -and $identityText.Contains('encrypt_option') -and $identityText.Contains("N'TRUE'"))
Check 'distinct transport and address failure receipts' ($identityText.Contains("THROW 51004,'PVH_FIXTURE_IDENTITY_TRANSPORT',1;") -and $identityText.Contains("THROW 51005,'PVH_FIXTURE_IDENTITY_AUTH_SCHEME',1;") -and $identityText.Contains("THROW 51006,'PVH_FIXTURE_IDENTITY_SERVER_IP',1;") -and $identityText.Contains("THROW 51007,'PVH_FIXTURE_IDENTITY_CLIENT_IP',1;") -and $identityText.Contains("THROW 51008,'PVH_FIXTURE_IDENTITY_PORT',1;") -and $identityText.Contains("THROW 51009,'PVH_FIXTURE_IDENTITY_ENCRYPTION',1;"))
Check 'exact configured machine and client host used for owned containers' ($scriptBody.Contains("'--hostname',`$plan.MachineHost") -and $scriptBody.Contains("'--hostname',`$plan.ClientHost") -and $scriptBody.Contains('{{.Config.Hostname}}'))
Check 'metadata cross-checks exact network member endpoint IDs, addresses and aliases' ($scriptBody.Contains('.EndpointID') -and $scriptBody.Contains('.NetworkID') -and $scriptBody.Contains('.IPAddress') -and $scriptBody.Contains('.IPPrefixLen') -and $scriptBody.Contains('.Gateway') -and $scriptBody.Contains('.IPv4Address') -and $scriptBody.Contains('.Aliases'))
Check 'server and client SQL IPs require canonical exact values with no fallback' ($identityText.Contains('IS NULL') -and $identityText.Contains('COLLATE Latin1_General_100_BIN2') -and $identityText.Contains('$($endpointBinding.SqlIp)') -and $identityText.Contains('$($endpointBinding.ClientIp)') -and $identityText -cnotmatch '(?i)LIKE|SUBSTRING|RTRIM|::ffff|127\.0\.0\.1')
Check 'endpoint flag initialized false and source requires all three proof flags' ($scriptBody.Contains('$endpointBindingVerified=$false') -and $scriptBody.Contains('if(!$tlsLoginVerified -or !$instanceIdentityVerified -or !$endpointBindingVerified){throw ''IDENTITY_GATE''}'))
Check 'owned endpoint binding verified before and during effects' ($scriptBody.Contains('Read-EndpointBinding') -and $scriptBody.Contains('Assert-EndpointBinding') -and $scriptBody.Contains('BindingSha256') -and $scriptBody.Contains('$endpointBindingVerified'))
Check 'identity has fixed separate marker' ($identityText.Contains("SELECT 'PVH_FIXTURE_IDENTITY_OK';") -and !$identityText.Contains("SELECT 'PVH_FIXTURE_TLS_OK';"))
Check 'positive stages before gated source: all three flags required' ($scriptBody.Contains('$stage=''TLS_IDENTITY''') -and $scriptBody.Contains('if(!$tlsLoginVerified -or !$instanceIdentityVerified -or !$endpointBindingVerified){throw ''IDENTITY_GATE''}') -and $scriptBody.IndexOf('if(!$tlsLoginVerified -or !$instanceIdentityVerified -or !$endpointBindingVerified){throw ''IDENTITY_GATE''}') -lt $scriptBody.IndexOf('$stage=''SOURCE_ID'''))
Check 'identity accepts exact zero exit marker only' ((Get-PvhFixtureIdentityDiagnostic 0 'PVH_FIXTURE_IDENTITY_OK').Category -ceq 'ACCEPTED')
Check 'TLS login marker alone not identity' ((Get-PvhFixtureIdentityDiagnostic 0 'PVH_FIXTURE_TLS_OK').Category -ceq 'OTHER_FAILURE')
Check 'missing identity marker rejected' ((Get-PvhFixtureIdentityDiagnostic 0 '').Category -ceq 'OTHER_FAILURE')
Check 'identity marker with extra output rejected' ((Get-PvhFixtureIdentityDiagnostic 0 "PVH_FIXTURE_IDENTITY_OK`nunexpected").Category -ceq 'OTHER_FAILURE')
Check 'identity marker on nonzero exit rejected' ((Get-PvhFixtureIdentityDiagnostic 1 'PVH_FIXTURE_IDENTITY_OK').Category -ceq 'OTHER_FAILURE')
foreach($case in @(
    @{Number=51001;Marker='PVH_FIXTURE_IDENTITY_DB';Category='DB_MISMATCH'},
    @{Number=51002;Marker='PVH_FIXTURE_IDENTITY_VERSION';Category='VERSION_MISMATCH'},
    @{Number=51003;Marker='PVH_FIXTURE_IDENTITY_MACHINE';Category='MACHINE_MISMATCH'},
    @{Number=51004;Marker='PVH_FIXTURE_IDENTITY_TRANSPORT';Category='TRANSPORT_MISMATCH'},
    @{Number=51005;Marker='PVH_FIXTURE_IDENTITY_AUTH_SCHEME';Category='AUTH_SCHEME_MISMATCH'},
    @{Number=51006;Marker='PVH_FIXTURE_IDENTITY_SERVER_IP';Category='SERVER_IP_MISMATCH'},
    @{Number=51007;Marker='PVH_FIXTURE_IDENTITY_CLIENT_IP';Category='CLIENT_IP_MISMATCH'},
    @{Number=51008;Marker='PVH_FIXTURE_IDENTITY_PORT';Category='PORT_MISMATCH'},
    @{Number=51009;Marker='PVH_FIXTURE_IDENTITY_ENCRYPTION';Category='ENCRYPTION_MISMATCH'}
)){
    $native="Msg $($case.Number), Level 16, State 1, Server synthetic-host-sentinel, Line 1`n$($case.Marker)"
    $identity=Get-PvhFixtureIdentityDiagnostic 1 $native
    Check 'matching distinct fixed message and number' ($identity.Category -ceq $case.Category -and $identity.ExitCode -eq 1)
    Check 'fixed message alone not proof' ((Get-PvhFixtureIdentityDiagnostic 1 $case.Marker).Category -ceq 'OTHER_FAILURE')
    Check 'number alone not proof' ((Get-PvhFixtureIdentityDiagnostic 1 "Msg $($case.Number), Level 16, State 1").Category -ceq 'OTHER_FAILURE')
    Check 'zero exit cannot establish error' ((Get-PvhFixtureIdentityDiagnostic 0 $native).Category -ceq 'OTHER_FAILURE')
    Check 'mixed fixed error with positive marker refuses' ((Get-PvhFixtureIdentityDiagnostic 1 ($native+"`nPVH_FIXTURE_IDENTITY_OK")).Category -ceq 'OTHER_FAILURE')
    Check 'fixed error mixed with login or timeout refused' ((Get-PvhFixtureIdentityDiagnostic 1 ($native+"`nLogin timeout expired")).Category -ceq 'OTHER_FAILURE' -and (Get-PvhFixtureIdentityDiagnostic 1 ($native+"`nLogin failed for user")).Category -ceq 'OTHER_FAILURE')
}
$identity=Get-PvhFixtureIdentityDiagnostic 1 "Msg 51003, Level 16, State 1, Server synthetic-host-sentinel, Line 1`nPVH_FIXTURE_IDENTITY_MACHINE"
Check 'identity diagnostic fixed exact fields' ((@($identity.PSObject.Properties.Name) -join '|') -ceq 'Phase|ExitCode|Category|HasExactMarker|HasDbMismatch|HasVersionMismatch|HasMachineMismatch|HasTransportMismatch|HasAuthSchemeMismatch|HasServerIpMismatch|HasClientIpMismatch|HasPortMismatch|HasEncryptionMismatch|HasAuth|HasTimeout|HasOtherSqlError')
Check 'identity diagnostic no raw host or message text' (($identity|ConvertTo-Json -Compress) -cnotmatch 'synthetic-host-sentinel|Server |Msg 51003|PVH_FIXTURE_IDENTITY_MACHINE')
Check 'generic syntax/timeout/auth not identity proof' ((Get-PvhFixtureIdentityDiagnostic 1 'syntax error').Category -ceq 'OTHER_FAILURE' -and (Get-PvhFixtureIdentityDiagnostic 1 'Login timeout expired').Category -ceq 'OTHER_FAILURE' -and (Get-PvhFixtureIdentityDiagnostic 1 'Login failed for user').Category -ceq 'OTHER_FAILURE')
Check 'multiple SQL error numbers refuse classification' ((Get-PvhFixtureIdentityDiagnostic 1 "Msg 51003, Level 16`nPVH_FIXTURE_IDENTITY_MACHINE`nMsg 102, Level 15").Category -ceq 'OTHER_FAILURE')
# Evaluate only the exact final blocked JSON pipeline, with synthetic variables.
$expectedEnvelope='[pscustomobject]@{State=''SYNTHETIC_SQL_FIXTURE_BLOCKED'';Stage=$stage;FailureCode=$failureCode;IdleDiagnostic=$idleDiagnostic;FirstGuard=$firstGuard;LastGuard=$lastGuard;TlsDiagnostic=$tlsDiagnostic;IdentityDiagnostic=$identityDiagnostic;TlsLoginVerified=$tlsLoginVerified;InstanceIdentityVerified=$instanceIdentityVerified;EndpointBindingVerified=$endpointBindingVerified;EndpointBindingSha256=$endpointBindingSha256;CleanupConfirmed=$clean;OperationalBackupVerified=$false;CanOperate=$false}|ConvertTo-Json -Compress'
$envelopeAst=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.PipelineAst] -and $n.Extent.Text -ceq $expectedEnvelope},$true))
Check 'exact final blocked pipeline only' ($envelopeAst.Count -eq 1)
$stage='ACQUIRE';$failureCode='IDLE_SET_CHANGED';$idleDiagnostic=$delta
$firstGuard=[pscustomobject]@{Cpu=@(11,12,13);FreeKiB=@(10000000,10000001,10000002);IdleWorkers=2;ActiveActions=0}
$lastGuard=$firstGuard;$clean=$true;$tlsDiagnostic=$tls;$identityDiagnostic=$identity;$tlsLoginVerified=$false;$instanceIdentityVerified=$false;$endpointBindingVerified=$false;$endpointBindingSha256=$null
$blockedJson=& ([scriptblock]::Create($envelopeAst[0].Extent.Text))
$blocked=$blockedJson|ConvertFrom-Json
Check 'blocked envelope exact top-level keys and flags' ((@($blocked.PSObject.Properties.Name) -join '|') -ceq 'State|Stage|FailureCode|IdleDiagnostic|FirstGuard|LastGuard|TlsDiagnostic|IdentityDiagnostic|TlsLoginVerified|InstanceIdentityVerified|EndpointBindingVerified|EndpointBindingSha256|CleanupConfirmed|OperationalBackupVerified|CanOperate' -and $blocked.State -ceq 'SYNTHETIC_SQL_FIXTURE_BLOCKED' -and $blocked.Stage -ceq 'ACQUIRE' -and $blocked.FailureCode -ceq 'IDLE_SET_CHANGED' -and $blocked.CleanupConfirmed -eq $true -and $blocked.OperationalBackupVerified -eq $false -and $blocked.CanOperate -eq $false)
Check 'full JSON preserves exact nested diagnostic fields and values' ((@($blocked.IdleDiagnostic.PSObject.Properties.Name) -join '|') -ceq 'GuardOrdinal|Checkpoint|NODEMODE|VBCS' -and (@($blocked.IdleDiagnostic.NODEMODE.PSObject.Properties.Name) -join '|') -ceq 'Before|After|Added|Removed' -and $blocked.IdleDiagnostic.NODEMODE.Added -eq 1 -and $blocked.IdleDiagnostic.VBCS.Removed -eq 0 -and $blocked.IdleDiagnostic.Checkpoint -ceq 'ACQUIRE_COPY')
Check 'TLS telemetry remains nested and exact in blocked envelope' ((@($blocked.TlsDiagnostic.PSObject.Properties.Name) -join '|') -ceq 'Phase|ExitCode|Category|HasOfficialName|HasLegacyName|HasCa|HasAuth|HasTimeout|HasPositiveMarker|HasExactMarker|HasGenericCertificate|HasUnclassifiedCertificateLine' -and $blocked.TlsDiagnostic.HasOfficialName -eq $true -and $blocked.TlsDiagnostic.Category -ceq 'CERTIFICATE_REJECTED_NAME')
Check 'identity telemetry and gate flags in blocked envelope' ($blocked.IdentityDiagnostic.Category -ceq 'MACHINE_MISMATCH' -and $blocked.TlsLoginVerified -eq $false -and $blocked.InstanceIdentityVerified -eq $false -and $blocked.EndpointBindingVerified -eq $false -and $null -eq $blocked.EndpointBindingSha256)
Check 'full blocked JSON bounded and no raw fields' ([Text.Encoding]::UTF8.GetByteCount($blockedJson) -lt 4096 -and $blockedJson -cnotmatch 'fiction|101|102|103|104|CommandLine|ProcessId|StartTime|PrivatePath|Password|Secret|fixture-secret-sentinel|fiction|key\.pem|subject name does not match host name|synthetic-host-sentinel|PVH_FIXTURE_IDENTITY_MACHINE|172\.30\.10\.[0-9]+')
$idleDiagnostic=$null;$tlsDiagnostic=$null;$identityDiagnostic=$null
$nullEnvelope=(& ([scriptblock]::Create($envelopeAst[0].Extent.Text)))|ConvertFrom-Json
Check 'unavailable diagnostic preserves blocked flags' ($null -eq $nullEnvelope.IdleDiagnostic -and $null -eq $nullEnvelope.TlsDiagnostic -and $null -eq $nullEnvelope.IdentityDiagnostic -and $nullEnvelope.OperationalBackupVerified -eq $false -and $nullEnvelope.CanOperate -eq $false)
Write-Output "PASS: $passed/$count guard checks; no Docker/SQL/network."
