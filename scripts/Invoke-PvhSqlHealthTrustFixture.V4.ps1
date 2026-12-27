#Requires -Version 7.2
# Synthetic isolated SQL health trust fixture only. Requires explicit reviewed scope and exclusive slot.
param([switch]$RunSynthetic,[switch]$AcceptSqlDeveloperFixtureLicense)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$RunSynthetic -or !$AcceptSqlDeveloperFixtureLicense){Write-Host 'BLOCKED: EXPLICIT_SYNTHETIC_ONLY';exit 2}
$w='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Worktrees\PVH-SQL-HealthTrust-a5b00b2'
$module=Join-Path $w 'scripts/PvhSqlHealthTrustFixture.Guards.psm1'
$test=Join-Path $w 'scripts/Test-PvhSqlHealthTrustFixture.Guards.ps1'
$prior=Join-Path $w 'scripts/Invoke-PvhApiTlsCandidateFixture.EfRuntimeIdentityV2.ps1'
$template='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Maintenance-Plan-20261226\Dockerfile.trust-candidate.INERT'
if((Get-FileHash -LiteralPath $module).Hash -cne 'EDC3FA07555915260D417E6D9CCD17D6501885B12DEA535E54F1FCEF7815A2A5' -or
   (Get-FileHash -LiteralPath $test).Hash -cne 'F95D20CF18405E8903782CE456436A3894D1287762C5665F4DBD83269E187241' -or
   (Get-FileHash -LiteralPath $prior).Hash -cne '15C60EAF32414883A4CE6ABF826B47D0B08F1546AFBADF05AAC16FF7BB9BD62B' -or
   (Get-FileHash -LiteralPath $template).Hash -cne 'F90E1692F085974BAC07B80325740705A22C6B7B06FD7ACC0087AACE6EB46788'){throw 'HEALTH_PIN'}
$runtimeModule=Join-Path $w 'scripts/PvhSqlHealthTrustFixture.RuntimeMetadataV3.psm1'
$runtimeTest=Join-Path $w 'scripts/Test-PvhSqlHealthTrustFixture.RuntimeMetadataV3.ps1'
if((Get-FileHash -LiteralPath $runtimeModule).Hash -cne '98466887FBD3D9CC06B0F65F72E25FEE0AEE118814E0B3500FF0F9BCE70F5574' -or
   (Get-FileHash -LiteralPath $runtimeTest).Hash -cne '3AAACDB68A8501C9FC8E5A7A03FA2755CDBFCEDAEFD350234D786EB3DEC3407C'){throw 'HEALTH_RUNTIME_PIN'}
$loginModule=Join-Path $w 'scripts/PvhSqlHealthTrustFixture.LoginDiagnosticV4.psm1'
$loginTest=Join-Path $w 'scripts/Test-PvhSqlHealthTrustFixture.LoginDiagnosticV4.ps1'
if((Get-FileHash -LiteralPath $loginModule).Hash -cne 'B60858968708A9979617ADBFA9B0CCFBD7B9FF7A0A8B9A9EA75BA40CE8606A40' -or
   (Get-FileHash -LiteralPath $loginTest).Hash -cne '6750D4191E7FC5F5CF407BC1D51A4D26AE69F7AFEC7CA87FBAC29B6863CB5B93'){throw 'HEALTH_LOGIN_PIN'}
Import-Module $loginModule -Force
Import-Module $module -Force
Import-Module $runtimeModule -Force
Import-Module (Join-Path $w 'scripts/PvhSqlBackupRestoreFixture.Guards.psm1') -Force
$tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($prior,[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'HEALTH_PRIOR_AST'}
# Extract only exact reviewed utility definitions, never execute prior fixture body.
foreach($name in @('Invoke-Bounded','Dock','D','O','Resource-Sample','Assert-Idle','IdOK','Assert-PrivateDir','PathOf','Assert-PrivateFile','Assert-Removed')){
 $nodes=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name},$true))
 if($nodes.Count -ne 1){throw 'HEALTH_PRIOR_AST'}
 . ([ScriptBlock]::Create($nodes[0].Extent.Text))
}
$plan=New-PvhSqlHealthPlan ([guid]::NewGuid())
$docker='C:\Program Files\Docker\Docker\resources\bin\docker.exe'
$openssl='C:\Program Files\Git\usr\bin\openssl.exe'
$baseImage='sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f'
$labelKey='pvh.sql.health.fixture';$label="$labelKey=$($plan.Run)"
$privateRoot=[IO.Path]::GetFullPath([Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData))
$privateDir=Join-Path $privateRoot ('PVH-SqlFixture-'+$plan.Run)
$privateNames=@('ca.crt','ca.key','ca.srl','server.crt','server.key','server.csr','extensions.txt','mssql.conf','sa.secret','health.secret','sql.env')
$privateCreated=$false;$networkId=$null;$volumes=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$containers=@{};$trustedImage=$null;$baseTagged=$false;$trustTagged=$false;$baseOriginalTags=@();$sqlId=$null;$clientId=$null;$binding=$null
$began=[DateTimeOffset]::UtcNow;$stage='PREFLIGHT';$clean=$true;$success=$false;$effectAmbiguous=$false
$identity=$false;$caRejected=$false;$sanRejected=$false;$healthVerified=$false;$uidVerified=$false;$prepUidVerified=$false;$baseUidVerified=$false;$candidateUidVerified=$false;$trustedIdentity=$false;$originalIdentity=$false;$failure='UNCLASSIFIED';$lastHealth='NOT_CHECKED';$caHash=$null;$uid=$null;$gid=$null
function Guard([bool]$long=$false){
 if([DateTimeOffset]::UtcNow-$began -gt [timespan]::FromMinutes(25)){throw 'HEALTH_LIFETIME'}
 $delay=if($long){8}else{2}
 $a=Resource-Sample;Start-Sleep -Seconds $delay;$b=Resource-Sample;Assert-Idle $a $b;Start-Sleep -Seconds $delay;$c=Resource-Sample;Assert-Idle $b $c
}
function Read-Residual {
 $c=@((D @('ps','-aq','--filter',('label='+$labelKey))) -split '\r?\n'|Where-Object{$_}).Count
 $n=@((D @('network','ls','-q','--filter',('label='+$labelKey))) -split '\r?\n'|Where-Object{$_}).Count
 $v=@((D @('volume','ls','-q','--filter',('label='+$labelKey))) -split '\r?\n'|Where-Object{$_}).Count
 $i=@((D @('image','ls','-aq','--filter',('label='+$labelKey))) -split '\r?\n'|Where-Object{$_}|Sort-Object -Unique).Count
 $d=@(Get-ChildItem -LiteralPath $privateRoot -Directory -Filter 'PVH-SqlFixture-*' -Force).Count
 return "$c/$n/$v/$i/$d"
}
function Assert-Network {
 if(!(IdOK $networkId)){throw 'HEALTH_NETWORK_ID'}
 $x=D @('network','inspect','--format','{{.ID}}|{{.Name}}|{{.Internal}}|{{.Driver}}|{{index .Labels "pvh.sql.health.fixture"}}',$networkId)
 if($x -cne "$networkId|$($plan.Network)|true|bridge|$($plan.Run)"){throw 'HEALTH_NETWORK_OWNERSHIP'}
}
function Assert-Volume([string]$name){
 if($name -cnotin @($plan.DataVolume,$plan.SecretVolume) -or !$volumes.Contains($name)){throw 'HEALTH_VOLUME_UNOWNED'}
 $x=D @('volume','inspect','--format','{{.Name}}|{{.Driver}}|{{index .Labels "pvh.sql.health.fixture"}}',$name)
 if($x -cne "$name|local|$($plan.Run)"){throw 'HEALTH_VOLUME_OWNERSHIP'}
}
function Assert-VolumeConsumers([string]$name,[string[]]$expected){
 Assert-Volume $name
 $found=@((D @('ps','-a','--filter',"volume=$name",'--no-trunc','--format','{{.ID}}')) -split '\r?\n'|Where-Object{$_})
 if($found.Count -ne $expected.Count -or @($found|Where-Object{$_ -cnotin $expected}).Count){throw 'HEALTH_VOLUME_CONSUMERS'}
}
function Register-Container([string]$id,[string]$name,[string]$image,[string]$role){
 if(!(IdOK $id) -or $containers.ContainsKey($id) -or $role -cnotin @('PREP','CLIENT','SQL')){throw 'HEALTH_CONTAINER_ID'}
 $containers[$id]=@{Name=$name;Image=$image;Role=$role}
 Assert-ContainerBasic $id
 # Basic ownership is now exact even if the subsequent semantic check fails.
 $script:effectAmbiguous=$false
 Assert-Container $id
}
function Assert-ContainerBasic([string]$id){
 if(!(IdOK $id) -or !$containers.ContainsKey($id)){throw 'HEALTH_CONTAINER_UNOWNED'}
 $r=$containers[$id];$isSql=$r.Role -ceq 'SQL';$isPrep=$r.Role -ceq 'PREP'
 $memory=if($isSql){3221225472}else{536870912};$cpu=if($isSql){1000000000}else{500000000}
 $user=if($isSql){'mssql'}else{'0'}
 $v=D @('container','inspect','--format','{{.Id}}|{{.Name}}|{{.Image}}|{{index .Config.Labels "pvh.sql.health.fixture"}}|{{.Config.User}}|{{if index .HostConfig "Privileged"}}true{{else}}false{{end}}|{{if index .HostConfig "PublishAllPorts"}}true{{else}}false{{end}}|{{if index .HostConfig "Binds"}}{{len (index .HostConfig "Binds")}}{{else}}0{{end}}|{{if index .HostConfig "PortBindings"}}{{len (index .HostConfig "PortBindings")}}{{else}}0{{end}}|{{.HostConfig.Memory}}|{{.HostConfig.NanoCpus}}',$id)
 if($v -cne "$id|/$($r.Name)|$($r.Image)|$($plan.Run)|$user|false|false|0|0|$memory|$cpu"){throw 'HEALTH_CONTAINER_OWNERSHIP'}
 $mounts=@((D @('container','inspect','--format','{{range .Mounts}}{{.Type}}|{{.Name}}|{{.Destination}}|{{.RW}}{{println}}{{end}}',$id)) -split '\r?\n'|Where-Object{$_})
 $wanted=@()
 if($isSql -or $isPrep){
  $wanted+=("volume|$($plan.DataVolume)|/var/opt/mssql|true")
  $rw=if($isSql){'false'}else{'true'}
  $wanted+=("volume|$($plan.SecretVolume)|/run/secrets|$rw")
 }
 if($mounts.Count -ne $wanted.Count -or @($mounts|Where-Object{$_ -cnotin $wanted}).Count){throw 'HEALTH_CONTAINER_MOUNT'}
 $mode=D @('container','inspect','--format','{{.HostConfig.NetworkMode}}',$id)
 if($isPrep){if($mode -cne 'none'){throw 'HEALTH_PREP_NETWORK'}}
 elseif($mode -cnotin @($networkId,$plan.Network)){throw 'HEALTH_CONTAINER_NETWORK'}
 if($isSql){
  $meta=D @('container','inspect','--format','{{.Image}}|linux|amd64|{{json .Config.User}}|{{json .Config.Entrypoint}}|{{json .Config.Cmd}}',$id)
  if(!(Test-PvhSqlHealthImageIdentity $meta $r.Image)){throw 'HEALTH_RUNTIME_IDENTITY'}
 }
}
function Assert-Container([string]$id){
 Assert-ContainerBasic $id
 if($containers[$id].Role -ceq 'SQL'){
  $metadata=D @('container','inspect','--format','{{json .Config.Healthcheck}}',$id)
  if(!(Test-PvhSqlHealthRuntimeMetadata $metadata)){throw 'HEALTH_RUNTIME_COMMAND'}
 }
}
function Read-Record([string]$id){
 Assert-Container $id
 $x=D @('container','inspect','--format','{{range $k,$v := .NetworkSettings.Networks}}{{$k}}|{{$v.NetworkID}}|{{$v.EndpointID}}|{{$v.IPAddress}}|{{$v.IPPrefixLen}}|{{json $v.Gateway}}|{{range $v.Aliases}}{{.}};{{end}}|{{json $v.GlobalIPv6Address}}|{{json $v.GlobalIPv6PrefixLen}}|{{json $v.IPv6Gateway}}|{{json (index $v "IPAMConfig")}}{{println}}{{end}}',$id)
 $v=$x.Split('|');if($x.Length -gt 1024 -or $x -match '[\r\n]' -or $v.Count -ne 11 -or $v[0] -cne $plan.Network -or $v[4] -cnotmatch '^[1-9][0-9]?$' -or !$v[6].EndsWith(';')){throw 'HEALTH_ENDPOINT_RECORD'}
 return @{Id=$id;NetworkId=$v[1];Endpoint=$v[2];Ip=$v[3];Prefix=[int]$v[4];Gateway=$v[5];Aliases=@($v[6].TrimEnd(';').Split(';'));IPv6=$v[7];IPv6Prefix=$v[8];IPv6Gateway=$v[9];Ipam=$v[10];Host=(D @('container','inspect','--format','{{.Config.Hostname}}',$id))}
}
function Read-Binding {
 Assert-Network;Assert-Container $sqlId;Assert-Container $clientId
 Assert-VolumeConsumers $plan.DataVolume @($sqlId);Assert-VolumeConsumers $plan.SecretVolume @($sqlId)
 $ipam=D @('network','inspect','--format','{{range .IPAM.Config}}{{.Subnet}}|{{.Gateway}}{{println}}{{end}}',$networkId)
 if($ipam -cnotmatch '^([^|\r\n]+)\|([^|\r\n]+)$'){throw 'HEALTH_IPAM_META'}
 $subnet=$Matches[1];$gateway=$Matches[2]
 $members=D @('network','inspect','--format','{{range $k,$v := .Containers}}{{$k}}|{{$v.EndpointID}}|{{$v.IPv4Address}}|{{json $v.IPv6Address}}{{println}}{{end}}',$networkId)
 return New-PvhSqlHealthBinding -Plan $plan -NetworkId $networkId -Sql (Read-Record $sqlId) -Client (Read-Record $clientId) -Members $members -Subnet $subnet -Gateway $gateway -EnableIPv6 (D @('network','inspect','--format','{{.EnableIPv6}}',$networkId))
}
function Assert-Binding {
 Guard
 if($null -eq $binding -or (Read-Binding).BindingSha256 -cne $binding.BindingSha256){throw 'HEALTH_BINDING_CHANGED'}
}
function Admin-Sql([string]$batch){
 Assert-Binding
 # Only fixed trusted synthetic client, fixed master, stdin batch; password not argv.
 $shell='set -eu; test -s /tmp/pvh-sa.secret; export SQLCMDPASSWORD="$(cat /tmp/pvh-sa.secret)"; exec /opt/mssql-tools18/bin/sqlcmd -S tcp:sqlserver,1433 -U sa -d master -N -b -r 1 -l 5 -t 10 -W -h -1'
 return Dock @('exec','-i',$clientId,'/bin/sh','-c',$shell) ($batch+[Environment]::NewLine+'GO'+[Environment]::NewLine) 20
}
function Identity-Batch {
 return @"
SET NOCOUNT ON;
IF ISNULL(DB_NAME(),N'') COLLATE Latin1_General_100_BIN2<>N'master' OR ISNULL(TRY_CONVERT(int,SERVERPROPERTY('ProductMajorVersion')),-1)<>16
 OR ISNULL(CONVERT(nvarchar(128),SERVERPROPERTY('Edition')),N'') COLLATE Latin1_General_100_BIN2 NOT LIKE N'Developer Edition%'
 OR ISNULL(CONVERT(nvarchar(40),CONNECTIONPROPERTY('net_transport')),N'') COLLATE Latin1_General_100_BIN2<>N'TCP'
 OR ISNULL(CONVERT(nvarchar(40),CONNECTIONPROPERTY('auth_scheme')),N'') COLLATE Latin1_General_100_BIN2<>N'SQL'
 OR ISNULL(CONVERT(nvarchar(48),CONNECTIONPROPERTY('local_net_address')),N'') COLLATE Latin1_General_100_BIN2<>N'$($binding.SqlIp)'
 OR ISNULL(CONVERT(nvarchar(48),CONNECTIONPROPERTY('client_net_address')),N'') COLLATE Latin1_General_100_BIN2<>N'$($binding.ClientIp)'
 OR ISNULL(TRY_CONVERT(int,CONNECTIONPROPERTY('local_tcp_port')),-1)<>1433
 OR (SELECT COUNT(*) FROM sys.dm_exec_connections WHERE session_id=@@SPID AND CONVERT(nvarchar(40),encrypt_option) COLLATE Latin1_General_100_BIN2=N'TRUE')<>1
 OR (SELECT COUNT(*) FROM sys.databases WHERE database_id>4)<>0
 THROW 51000,'PVH_HEALTH_IDENTITY',1;
SELECT 'PVH_FIXTURE_IDENTITY_OK';
"@
}
function Wait-Identity {
 for($i=0;$i -lt 24;$i++){
  $r=Admin-Sql (Identity-Batch)
  if(Test-PvhFixturePositiveMarker $r.Code $r.Output $r.Error 'PVH_FIXTURE_IDENTITY_OK'){return}
  $diag=Get-PvhFixtureTlsDiagnostic 'TLS_TRUSTED' $r.Code ($r.Output+[Environment]::NewLine+$r.Error)
  if($diag.Category -cne 'STARTUP_ONLY'){throw 'HEALTH_SQL_IDENTITY'}
  Start-Sleep -Seconds 5
 }
 throw 'HEALTH_SQL_STARTUP'
}
function Assert-HealthLoginRole {
 if($plan.HealthLogin -cnotmatch '^pvh_health_[a-f0-9]{32}$'){throw 'HEALTH_FAKE_LOGIN_SHAPE'}
 $roleBatch=@"
SET NOCOUNT ON;
IF ISNULL(DB_NAME(),N'') COLLATE Latin1_General_100_BIN2<>N'master' OR SUSER_ID(N'$($plan.HealthLogin)') IS NULL THROW 51011,'PVH_HEALTH_ROLE_FENCE',1;
EXECUTE AS LOGIN=N'$($plan.HealthLogin)';
BEGIN TRY
 IF ISNULL(SUSER_SNAME(),N'') COLLATE Latin1_General_100_BIN2<>N'$($plan.HealthLogin)' OR ISNULL(DB_NAME(),N'') COLLATE Latin1_General_100_BIN2<>N'master' THROW 51012,'PVH_HEALTH_ROLE_IDENTITY',1;
 IF ISNULL(IS_SRVROLEMEMBER('sysadmin'),-1)<>0 THROW 51021,'PVH_HEALTH_ROLE_SYSADMIN',1;
 IF ISNULL(IS_SRVROLEMEMBER('dbcreator'),-1)<>0 THROW 51022,'PVH_HEALTH_ROLE_DBCREATOR',1;
 IF ISNULL(IS_SRVROLEMEMBER('securityadmin'),-1)<>0 THROW 51023,'PVH_HEALTH_ROLE_SECURITYADMIN',1;
 IF ISNULL(HAS_PERMS_BY_NAME(NULL,NULL,'CONTROL SERVER'),-1)<>0 THROW 51024,'PVH_HEALTH_ROLE_CONTROL_SERVER',1;
 IF ISNULL(HAS_PERMS_BY_NAME(NULL,NULL,'ALTER ANY DATABASE'),-1)<>0 THROW 51025,'PVH_HEALTH_ROLE_ALTER_ANY_DATABASE',1;
 IF ISNULL(HAS_PERMS_BY_NAME(NULL,NULL,'CREATE ANY DATABASE'),-1)<>0 THROW 51026,'PVH_HEALTH_ROLE_CREATE_ANY_DATABASE',1;
 IF ISNULL(IS_MEMBER('db_owner'),-1)<>0 THROW 51027,'PVH_HEALTH_ROLE_DB_OWNER',1;
END TRY
BEGIN CATCH
 REVERT;
 THROW;
END CATCH;
REVERT;
SELECT 'PVH_HEALTH_ROLE_OK';
"@
 $r=Admin-Sql $roleBatch
 $receipt=Get-PvhSqlHealthLoginReceipt 'ROLE' $r.Code $r.Output $r.Error
 if($receipt -cne 'HEALTH_LOGIN_OK'){throw $receipt}
}
function Assert-RuntimeSecret([string]$id){
 Guard;Assert-Container $id
 $readable=D @('exec','--user','mssql',$id,'/bin/sh','-c','set -eu; test "$(id -u)" -gt 0; test -r /run/secrets/pvh_tls_health_password; test -s /run/secrets/pvh_tls_health_password; stat -c "%u|%g|%a" /run/secrets/pvh_tls_health_password; id -u; id -g')
 if(($readable -replace '\r\n',[char]10) -cne ("$uid|$gid|600"+[char]10+$uid+[char]10+$gid)){throw 'HEALTH_UID_SECRET'}
}
function Start-OwnedSql([string]$name,[string]$image,[string]$envFile){
 Guard;Assert-Network;Assert-VolumeConsumers $plan.DataVolume @();Assert-VolumeConsumers $plan.SecretVolume @();Assert-PrivateFile $envFile
 $script:effectAmbiguous=$true
 $id=D @('create','--pull','never','--label',$label,'--name',$name,'--hostname',$plan.SqlHost,'--network',$networkId,'--network-alias',$plan.Alias,'--network-alias',$plan.WrongAlias,'--dns','127.0.0.1','--memory','3g','--cpus','1','--mount',"type=volume,source=$($plan.DataVolume),target=/var/opt/mssql",'--mount',"type=volume,source=$($plan.SecretVolume),target=/run/secrets,readonly",'--env-file',$envFile,'--health-cmd',(Get-PvhSqlHealthCommand),'--health-interval','15s','--health-timeout','12s','--health-retries','10','--health-start-period','90s',$image)
 Register-Container $id $name $image 'SQL';$script:effectAmbiguous=$false
 Guard;Assert-Container $id;$null=D @('start',$id);return $id
}
function Assert-RunningCleanupNetwork([string]$id){
 Assert-ContainerBasic $id
 if($containers[$id].Role -ceq 'PREP'){
  $attached=D @('container','inspect','--format','{{len .NetworkSettings.Networks}}|{{range $k,$v := .NetworkSettings.Networks}}{{$k}}{{end}}',$id)
  if($attached -cne '1|none'){throw 'HEALTH_PREP_NETWORK'}
 }else{
  Assert-Network
  $attached=D @('container','inspect','--format','{{len .NetworkSettings.Networks}}|{{range $k,$v := .NetworkSettings.Networks}}{{$k}}|{{$v.NetworkID}}{{end}}',$id)
  if($attached -cne "1|$($plan.Network)|$networkId"){throw 'HEALTH_CLEANUP_NETWORK'}
  $members=@((D @('network','inspect','--format','{{range $k,$v := .Containers}}{{$k}}{{println}}{{end}}',$networkId)) -split '\r?\n'|Where-Object{$_})
  if($id -cnotin $members -or @($members|Where-Object{!$containers.ContainsKey($_)}).Count){throw 'HEALTH_CLEANUP_MEMBERS'}
  foreach($member in $members){Assert-ContainerBasic $member}
 }
}
function Remove-OwnedContainer([string]$id){
 # Ownership/volume/state is the cleanup gate, never the health semantic success gate.
 Assert-ContainerBasic $id
 $role=$containers[$id].Role
 if($role -cin @('SQL','PREP')){
  Assert-VolumeConsumers $plan.DataVolume @($id)
  Assert-VolumeConsumers $plan.SecretVolume @($id)
 }
 $state=D @('container','inspect','--format','{{.State.Status}}|{{.State.Running}}',$id)
 $parts=$state.Split('|')
 if($parts.Count -ne 2 -or $parts[1] -cnotin @('true','false')){throw 'HEALTH_CLEANUP_STATE'}
 $running=$parts[1] -ceq 'true';$networkVerified=$false
 if($running){Assert-RunningCleanupNetwork $id;$networkVerified=$true}
 $action=Get-PvhSqlHealthCleanupAction $parts[0] $running $true $true $true $networkVerified
 if($action -ceq 'REMOVE_STOPPED_OWNED'){$null=D @('rm',$id) '' 30}
 elseif($action -ceq 'REMOVE_RUNNING_OWNED'){$null=D @('rm','-f',$id) '' 30}
 else{throw 'HEALTH_CLEANUP_STATE'}
 Assert-Removed 'container' $id
 $containers.Remove($id)
}
$before=$null;$after=$null
try{
 if($env:DOCKER_HOST -or $env:DOCKER_CONTEXT){throw 'HEALTH_DOCKER_OVERRIDE'}
 $ctx=Invoke-Bounded $docker @('context','show')
 $ep=Invoke-Bounded $docker @('context','inspect','desktop-linux','--format','{{.Endpoints.docker.Host}}')
 if($ctx.Code -ne 0 -or $ep.Code -ne 0 -or !(Test-PvhFixtureEngineEndpoint $ctx.Output $ep.Output '' '')){throw 'HEALTH_CONTEXT'}
 Guard $true;$before=Read-Residual;if($before -cne '0/0/0/0/0'){throw 'HEALTH_RESIDUAL'}
 $imageFormat='{{.Id}}|{{.Os}}|{{.Architecture}}|{{json .Config.User}}|{{json .Config.Entrypoint}}|{{json .Config.Cmd}}'
 if(!(Test-PvhSqlHealthImageIdentity (D @('image','inspect','--format',$imageFormat,$baseImage)) $baseImage)){throw 'HEALTH_BASE_IMAGE'}
 $originalIdentity=$true
 $baseOriginalTags=@((D @('image','inspect','--format','{{range .RepoTags}}{{.}}{{println}}{{end}}',$baseImage)) -split '\r?\n'|Where-Object{$_ -and $_ -cne '<none>:<none>'})
 if(!$baseOriginalTags.Count){throw 'HEALTH_BASE_TAG_RETENTION'}
 $stage='PRIVATE_CA'
 if(Test-Path -LiteralPath $privateDir){throw 'HEALTH_PRIVATE_EXISTS'}
 $null=New-Item -ItemType Directory -Path $privateDir;$privateCreated=$true
 $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User
 $acl=[Security.AccessControl.DirectorySecurity]::new();$acl.SetAccessRuleProtection($true,$false);$acl.SetOwner($sid)
 $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
 Set-Acl -LiteralPath $privateDir -AclObject $acl;Assert-PrivateDir
 $ca=PathOf 'ca.crt';$caKey=PathOf 'ca.key';$crt=PathOf 'server.crt';$key=PathOf 'server.key';$csr=PathOf 'server.csr';$ext=PathOf 'extensions.txt'
 O @('req','-x509','-newkey','rsa:2048','-nodes','-keyout',$caKey,'-out',$ca,'-days','1','-subj','/CN=PVH Synthetic Health CA','-addext','basicConstraints=critical,CA:TRUE','-addext','keyUsage=critical,keyCertSign,cRLSign')
 O @('req','-newkey','rsa:2048','-nodes','-keyout',$key,'-out',$csr,'-subj','/CN=sqlserver')
 [IO.File]::WriteAllLines($ext,@('basicConstraints=critical,CA:FALSE','keyUsage=critical,digitalSignature,keyEncipherment','extendedKeyUsage=serverAuth','subjectAltName=DNS:sqlserver'),[Text.Encoding]::ASCII)
 O @('x509','-req','-in',$csr,'-CA',$ca,'-CAkey',$caKey,'-CAcreateserial','-out',$crt,'-days','1','-extfile',$ext)
 foreach($f in @($ca,$caKey,$crt,$key,$csr,$ext)){Assert-PrivateFile $f}
 O @('verify','-CAfile',$ca,'-verify_hostname','sqlserver',$crt)
 $caHash=(Get-FileHash -LiteralPath $ca -Algorithm SHA256).Hash
 $wrong=Invoke-Bounded $openssl @('verify','-CAfile',$ca,'-verify_hostname',$plan.WrongAlias,$crt)
 if($wrong.Code -eq 0 -or ($wrong.Output+$wrong.Error) -notmatch '(?i)hostname mismatch'){throw 'HEALTH_CERT_SAN_PREFLIGHT'}
 $conf=PathOf 'mssql.conf';[IO.File]::WriteAllLines($conf,@('[network]','forceencryption = 1','tlscert = /var/opt/mssql/pvh-server.crt','tlskey = /var/opt/mssql/pvh-server.key','tlsprotocols = 1.2'),[Text.Encoding]::ASCII)
 $sa=PathOf 'sa.secret';$health=PathOf 'health.secret';$envFile=PathOf 'sql.env'
 $saValue='Pvh!9a'+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
 $healthValue='Pvh!9a'+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
 [IO.File]::WriteAllText($sa,$saValue,[Text.Encoding]::ASCII);[IO.File]::WriteAllText($health,$healthValue,[Text.Encoding]::ASCII)
 [IO.File]::WriteAllLines($envFile,@('ACCEPT_EULA=Y','MSSQL_PID=Developer',('MSSQL_SA_PASSWORD='+$saValue),('PVH_SQL_HEALTH_LOGIN='+$plan.HealthLogin)),[Text.Encoding]::ASCII)
 $saValue=$null;foreach($f in @($conf,$sa,$health,$envFile)){Assert-PrivateFile $f}
 $stage='TRUST_BUILD'
 Guard;$probe=Dock @('image','inspect','--format','{{.Id}}',$plan.BaseTag)
 if($probe.Code -eq 0 -or ($probe.Output+$probe.Error) -notmatch '(?i)no such image|no such object'){throw 'HEALTH_BASE_TAG_EXISTS'}
 $probe=Dock @('image','inspect','--format','{{.Id}}',$plan.TrustTag)
 if($probe.Code -eq 0 -or ($probe.Output+$probe.Error) -notmatch '(?i)no such image|no such object'){throw 'HEALTH_TRUST_TAG_EXISTS'}
 $effectAmbiguous=$true;$null=D @('image','tag',$baseImage,$plan.BaseTag)
 if((D @('image','inspect','--format','{{.Id}}',$plan.BaseTag)) -cne $baseImage){throw 'HEALTH_BASE_TAG'}
 $baseTagged=$true;$effectAmbiguous=$false
 $trustRoot=Join-Path $privateDir 'trust-public';$null=New-Item -ItemType Directory -Path $trustRoot
 Copy-Item -LiteralPath $template -Destination (Join-Path $trustRoot 'Dockerfile')
 Copy-Item -LiteralPath $ca -Destination (Join-Path $trustRoot 'pvh-sql-ca.crt')
 $files=@(Get-ChildItem -LiteralPath $trustRoot -Force)
 if($files.Count -ne 2 -or @($files|Where-Object{$_.PSIsContainer -or ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $_.Name -cnotin @('Dockerfile','pvh-sql-ca.crt')}).Count -or
    (Get-FileHash -LiteralPath (Join-Path $trustRoot 'Dockerfile')).Hash -cne (Get-FileHash -LiteralPath $template).Hash -or
    (Get-FileHash -LiteralPath (Join-Path $trustRoot 'pvh-sql-ca.crt')).Hash -cne (Get-FileHash -LiteralPath $ca).Hash){throw 'HEALTH_TRUST_CONTEXT'}
 $builder=D @('buildx','inspect','desktop-linux')
 if($builder -notmatch '(?m)^Driver:\s+docker\s*$' -or $builder -notmatch '(?m)^Endpoint:\s+desktop-linux\s*$'){throw 'HEALTH_BUILDER'}
 Guard;$effectAmbiguous=$true
 $null=D @('buildx','build','--builder','desktop-linux','--load','--network=none','--pull=false','--platform','linux/amd64','--provenance=false','--sbom=false','--label',$label,'--build-arg',("PVH_TLS_BASE_IMAGE="+$plan.BaseTag),'--build-arg','PVH_TLS_ORIGINAL_USER=mssql','-t',$plan.TrustTag,$trustRoot) '' 120
 $trustedImage=D @('image','inspect','--format','{{.Id}}',$plan.TrustTag)
 if(!(Test-PvhSqlHealthImageIdentity (D @('image','inspect','--format',$imageFormat,$trustedImage)) $trustedImage) -or
    $trustedImage -ceq $baseImage -or (D @('image','inspect','--format','{{index .Config.Labels "pvh.sql.health.fixture"}}',$trustedImage)) -cne $plan.Run){throw 'HEALTH_TRUST_IMAGE'}
 $trustTagged=$true;$trustedIdentity=$true;$effectAmbiguous=$false
 $stage='ACQUIRE'
 Guard;$effectAmbiguous=$true;$networkId=D @('network','create','--internal','--label',$label,$plan.Network);Assert-Network;$effectAmbiguous=$false
 foreach($name in @($plan.DataVolume,$plan.SecretVolume)){
  $probe=Dock @('volume','inspect','--format','{{.Name}}',$name)
  if($probe.Code -eq 0 -or ($probe.Output+$probe.Error) -notmatch '(?i)no such volume'){throw 'HEALTH_VOLUME_EXISTS'}
  Guard;$effectAmbiguous=$true;if((D @('volume','create','--label',$label,$name)) -cne $name){throw 'HEALTH_VOLUME_CREATE'}
  $null=$volumes.Add($name);Assert-Volume $name;$effectAmbiguous=$false
 }
 $stage='PREPARE_UID'
 $prepCommand='set -eu; umask 077; uid=$(id -u mssql); gid=$(id -g mssql); test "$uid" -gt 0; install -d -m 700 -o "$uid" -g "$gid" /var/opt/mssql/data /run/secrets; chown "$uid:$gid" /var/opt/mssql; chmod 700 /var/opt/mssql; install -m 600 -o "$uid" -g "$gid" /tmp/server.key /var/opt/mssql/pvh-server.key; install -m 644 -o "$uid" -g "$gid" /tmp/server.crt /var/opt/mssql/pvh-server.crt; install -m 640 -o "$uid" -g "$gid" /tmp/mssql.conf /var/opt/mssql/mssql.conf; install -m 600 -o "$uid" -g "$gid" /tmp/health.secret /run/secrets/pvh_tls_health_password; test "$(stat -c "%u|%g|%a" /run/secrets/pvh_tls_health_password)" = "$uid|$gid|600"; su -s /bin/sh -c ''set -eu; test -r /run/secrets/pvh_tls_health_password; test -s /run/secrets/pvh_tls_health_password'' mssql; rm /tmp/server.key /tmp/health.secret; printf "PVH_HEALTH_PREP_OK|%s|%s\n" "$uid" "$gid"'
 Guard;$effectAmbiguous=$true
 $prep=D @('create','--pull','never','--label',$label,'--name',$plan.Prep,'--network','none','--memory','512m','--cpus','0.5','--user','0','--mount',"type=volume,source=$($plan.DataVolume),target=/var/opt/mssql",'--mount',"type=volume,source=$($plan.SecretVolume),target=/run/secrets",'--entrypoint','/bin/sh',$baseImage,'-c',$prepCommand)
 Register-Container $prep $plan.Prep $baseImage 'PREP';$effectAmbiguous=$false
 foreach($pair in @(@($key,'/tmp/server.key'),@($crt,'/tmp/server.crt'),@($conf,'/tmp/mssql.conf'),@($health,'/tmp/health.secret'))){
  Guard;Assert-PrivateFile $pair[0];Assert-Container $prep;$null=D @('cp',$pair[0],($prep+':'+$pair[1]))
 }
 Guard;Assert-Container $prep;$prepResult=D @('start','-a',$prep) '' 45
 if($prepResult -cnotmatch '^PVH_HEALTH_PREP_OK\|([1-9][0-9]{0,9})\|(0|[1-9][0-9]{0,9})$'){throw 'HEALTH_PREP_RECEIPT'}
 $uid=$Matches[1];$gid=$Matches[2];$prepUidVerified=$true
 Remove-OwnedContainer $prep
 $stage='CLIENT'
 Guard;$effectAmbiguous=$true
 $clientId=D @('create','--pull','never','--label',$label,'--name',$plan.Client,'--hostname',$plan.ClientHost,'--network',$networkId,'--network-alias',$plan.ClientHost,'--dns','127.0.0.1','--memory','512m','--cpus','0.5','--user','0','--entrypoint','/bin/sh',$trustedImage,'-c','set -eu; chmod 600 /tmp/pvh-sa.secret; exec sleep infinity')
 Register-Container $clientId $plan.Client $trustedImage 'CLIENT';$effectAmbiguous=$false
 Guard;Assert-PrivateFile $sa;Assert-Container $clientId;$null=D @('cp',$sa,($clientId+':/tmp/pvh-sa.secret'));$null=D @('start',$clientId)
 $stage='BASE_SQL'
 $sqlId=Start-OwnedSql $plan.Base $baseImage $envFile
 Assert-RuntimeSecret $sqlId;$baseUidVerified=$true
 $binding=Read-Binding;Wait-Identity;$identity=$true
 $stage='HEALTH_LOGIN_CREATE'
 Assert-Binding
 if($healthValue -cnotmatch '^Pvh!9a[A-F0-9]{48}$' -or $plan.HealthLogin -cnotmatch '^pvh_health_[a-f0-9]{32}$'){throw 'HEALTH_FAKE_LOGIN_SHAPE'}
 $loginBatch=@"
SET NOCOUNT ON;
IF ISNULL(DB_NAME(),N'') COLLATE Latin1_General_100_BIN2<>N'master' OR SUSER_ID(N'$($plan.HealthLogin)') IS NOT NULL THROW 51001,'PVH_HEALTH_LOGIN_EXISTS',1;
CREATE LOGIN [$($plan.HealthLogin)] WITH PASSWORD=N'$healthValue', CHECK_POLICY=ON, DEFAULT_DATABASE=[master];
SELECT 'PVH_HEALTH_LOGIN_CREATED';
"@
 $r=Admin-Sql $loginBatch;$loginBatch=$null;$healthValue=$null
 $receipt=Get-PvhSqlHealthLoginReceipt 'CREATE' $r.Code $r.Output $r.Error
 if($receipt -cne 'HEALTH_LOGIN_OK'){throw $receipt}
 $stage='HEALTH_LOGIN_ROLE'
 Assert-HealthLoginRole
 $stage='CA_NEGATIVE'
 Assert-Binding

 $r=Dock @('exec','--user','mssql',$sqlId,'/bin/sh','-c',(Get-PvhSqlHealthDiagnosticCommand $plan $false)) '' 20
 if(!(Test-PvhSqlHealthNegative 'CA' $r.Code ($r.Output+[Environment]::NewLine+$r.Error))){throw 'HEALTH_CA_NEGATIVE_FAILED'}
 $caRejected=$true
 $stage='CANDIDATE_SQL'
 Assert-Binding;Remove-OwnedContainer $sqlId;$sqlId=$null
 $sqlId=Start-OwnedSql $plan.Candidate $trustedImage $envFile
 Assert-RuntimeSecret $sqlId;$candidateUidVerified=$true;$uidVerified=$prepUidVerified -and $baseUidVerified -and $candidateUidVerified
 $binding=Read-Binding;Wait-Identity
 $stage='CANDIDATE_LOGIN_ROLE'
 Assert-HealthLoginRole
 Assert-Binding

 $stage='SAN_NEGATIVE'
 $r=Dock @('exec','--user','mssql',$sqlId,'/bin/sh','-c',(Get-PvhSqlHealthDiagnosticCommand $plan $true)) '' 20
 if(!(Test-PvhSqlHealthNegative 'SAN' $r.Code ($r.Output+[Environment]::NewLine+$r.Error))){throw 'HEALTH_SAN_NEGATIVE_FAILED'}
 $sanRejected=$true
 $stage='REAL_HEALTH'
 Assert-Binding
 for($i=0;$i -lt 24;$i++){
  Assert-Container $sqlId
  $lastHealth=D @('container','inspect','--format','{{if .State.Health}}{{.State.Health.Status}}{{else}}absent{{end}}',$sqlId)
  if($lastHealth -ceq 'healthy'){break}
  if($lastHealth -cne 'starting'){throw 'HEALTH_STATUS'}
  Start-Sleep -Seconds 5
 }
 if($lastHealth -cne 'healthy'){throw 'HEALTH_TIMEOUT'}
 Assert-Binding
 $r=Dock @('exec','--user','mssql',$sqlId,'/bin/sh','-c',(Get-PvhSqlHealthCommand)) '' 20
 if($r.Code -ne 0 -or $r.Output -cne '' -or $r.Error -cne ''){throw 'HEALTH_EXACT_COMMAND'}
 $healthVerified=$true;$success=$true;$stage='COMPLETE';$failure='NONE'
}catch{
 $msg=$_.Exception.Message
 if($msg -cmatch '^(HEALTH_[A-Z_]+|PVH_HEALTH_[A-Z_]+|CPU_HIGH|RAM_LOW|DISK_LOW|ACTION_PRESENT|IDLE_SET_CHANGED|IDLE_CHANGED|IDLE_BUSY)$'){$failure=$msg}
}finally{
 if($effectAmbiguous){$clean=$false}
 foreach($id in @($containers.Keys)){try{Remove-OwnedContainer $id}catch{$clean=$false}}
 foreach($name in @($volumes)){
  try{Assert-VolumeConsumers $name @();$null=D @('volume','rm',$name);Assert-Removed 'volume' $name;$null=$volumes.Remove($name)}catch{$clean=$false}
 }
 if($networkId){try{Assert-Network;if((D @('network','inspect','--format','{{len .Containers}}',$networkId)) -cne '0'){throw 'HEALTH_NETWORK_CONSUMERS'};$null=D @('network','rm',$networkId);Assert-Removed 'network' $networkId}catch{$clean=$false}}
 if($trustTagged){
  try{if((D @('image','inspect','--format','{{.Id}}|{{index .Config.Labels "pvh.sql.health.fixture"}}',$plan.TrustTag)) -cne "$trustedImage|$($plan.Run)"){throw 'HEALTH_TRUST_CLEANUP'}
   $null=D @('image','rm',$plan.TrustTag);$r=Dock @('image','inspect','--format','{{.Id}}',$plan.TrustTag);if($r.Code -eq 0 -or ($r.Output+$r.Error) -notmatch '(?i)no such image|no such object'){throw 'HEALTH_TRUST_CLEANUP'}
  }catch{$clean=$false}
 }
 if($baseTagged){
  try{
   if((D @('image','inspect','--format','{{.Id}}',$plan.BaseTag)) -cne $baseImage){throw 'HEALTH_BASE_CLEANUP'}
   $current=@((D @('image','inspect','--format','{{range .RepoTags}}{{.}}{{println}}{{end}}',$baseImage)) -split '\r?\n'|Where-Object{$_})
   if(@($baseOriginalTags|Where-Object{$_ -cnotin $current}).Count){throw 'HEALTH_BASE_RETENTION'}
   $null=D @('image','rm',$plan.BaseTag)
   if((D @('image','inspect','--format','{{.Id}}',$baseImage)) -cne $baseImage){throw 'HEALTH_BASE_RETENTION'}
   $tag=Dock @('image','inspect','--format','{{.Id}}',$plan.BaseTag);if($tag.Code -eq 0 -or ($tag.Output+$tag.Error) -notmatch '(?i)no such image|no such object'){throw 'HEALTH_BASE_CLEANUP'}
  }catch{$clean=$false}
 }
 if($privateCreated){
  try{
   Assert-PrivateDir;$all=@(Get-ChildItem -LiteralPath $privateDir -Force -Recurse)
   if(@($all|Where-Object{($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -or !$_.FullName.StartsWith($privateDir+'\',[StringComparison]::OrdinalIgnoreCase)}).Count){throw 'HEALTH_PRIVATE_CLEANUP'}
   Remove-Item -LiteralPath $privateDir -Recurse -Force;if(Test-Path -LiteralPath $privateDir){throw 'HEALTH_PRIVATE_CLEANUP'}
  }catch{$clean=$false}
 }
 try{$after=Read-Residual;if($after -cne '0/0/0/0/0'){$clean=$false}}catch{$clean=$false}
}
[pscustomobject]@{State=if($success -and $clean){'SYNTHETIC_SQL_HEALTH_TRUST_PASSED'}else{'SYNTHETIC_SQL_HEALTH_TRUST_BLOCKED'};Stage=$stage;FailureCode=$failure;OriginalImageIdentity=$originalIdentity;TrustedImageIdentity=$trustedIdentity;SqlIdentityVerified=$identity;PrepUidSecretVerified=$prepUidVerified;BaseUidSecretVerified=$baseUidVerified;CandidateUidSecretVerified=$candidateUidVerified;UidSecretVerified=$uidVerified;UnknownCaRejected=$caRejected;WrongSanRejected=$sanRejected;RealHealthVerified=$healthVerified;HealthStatus=if($lastHealth -cin @('healthy','starting','unhealthy','absent')){$lastHealth}else{'NOT_CHECKED'};BaseImage=$baseImage;TrustedImage=$trustedImage;CaSha256=$caHash;BindingSha256=if($binding){$binding.BindingSha256}else{$null};Uid=if($uidVerified){$uid}else{$null};Gid=if($uidVerified){$gid}else{$null};CleanupConfirmed=$clean;ResidualBefore=$before;ResidualAfter=$after;OperationalHomologation=$false;CanOperate=$false}|ConvertTo-Json -Compress
if(!$success -or !$clean){exit 2};exit 0
