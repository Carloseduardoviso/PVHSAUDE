#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Deny')]
param(
    [Parameter(ParameterSetName='SelfTest',Mandatory)][switch]$SelfTest,
    [Parameter(ParameterSetName='Fixture',Mandatory)][switch]$RunSynthetic,
    [Parameter(ParameterSetName='Fixture',Mandatory)][string]$SqlImageId,
    [Parameter(ParameterSetName='Fixture',Mandatory)][switch]$AcceptSqlDeveloperFixtureLicense,
    [Parameter(ParameterSetName='Fixture',Mandatory)][string]$BaseApiImageId,
    [Parameter(ParameterSetName='Fixture',Mandatory)][string]$BaseApiImageTag,
    [Parameter(ParameterSetName='Fixture',Mandatory)][ValidatePattern('^[A-F0-9]{64}$')][string]$ExpectedSchemaSha256
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if($SelfTest){ & (Join-Path $PSScriptRoot 'Test-PvhSqlBackupRestoreFixture.Guards.ps1'); exit 0 }
if(!$RunSynthetic -or !$AcceptSqlDeveloperFixtureLicense){Write-Output 'BLOCKED: EXPLICIT_SYNTHETIC_ONLY';exit 2}
Import-Module (Join-Path $PSScriptRoot 'PvhSqlBackupRestoreFixture.Guards.psm1') -Force
$diagnosticModule=Join-Path $PSScriptRoot 'PvhApiTlsCandidateFixture.Diagnostics.psm1'
if((Get-FileHash -LiteralPath $diagnosticModule).Hash -cne '21A55A0F6613CCF86EEF4CDDF14FB3511B61B3DFD0663C8B9DF9FCFAABEB6204'){Write-Output 'BLOCKED: DIAGNOSTIC_MODULE_PIN';exit 2}
Import-Module $diagnosticModule -Force
$batchModule=Join-Path $PSScriptRoot 'PvhApiTlsCandidateFixture.MigrationBatches.psm1'
if((Get-FileHash -LiteralPath $batchModule).Hash -cne '7D680846C94AFD821899057463B444202596C7ECEF2E208636874B19493754B4'){Write-Output 'BLOCKED: BATCH_MODULE_PIN';exit 2}
Import-Module $batchModule -Force
$efGuards=Join-Path $PSScriptRoot 'PvhApiTlsCandidateFixture.EfRuntimeIdentityV2Guards.psm1'
if((Get-FileHash -LiteralPath $efGuards).Hash -cne '5D619CA79A4D63DFC5780845096FEEBE98AAC9C8F195EADFCEDD7D429577FBFE'){Write-Output 'BLOCKED: EF_GUARD_PIN';exit 2}
Import-Module $efGuards -Force
if(!(Test-PvhFixtureImageId $SqlImageId)){Write-Output 'BLOCKED: IMAGE_PIN';exit 2}

# No target/path/SQL/secret input. Only one immutable SQL 2022 image, used
# for both the SQL container and the isolated ODBC18 client.
$plan=New-PvhFixturePlan ([guid]::NewGuid()) ([guid]::NewGuid()) ([guid]::NewGuid())
$ownerKey='pvh.sql.fixture'; $ownerLabel="$ownerKey=$($plan.Run)"
$docker='C:\Program Files\Docker\Docker\resources\bin\docker.exe'
$openssl='C:\Program Files\Git\usr\bin\openssl.exe'
$privateRoot=[IO.Path]::GetFullPath([Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData))
$privateDir=Join-Path $privateRoot ('PVH-SqlFixture-'+$plan.Run)
$networkId=$null;$sqlId=$null;$clientId=$null;$volumeCreated=$false;$privateCreated=$false;$acquisitionAmbiguous=$false
$privateNames=@('ca.crt','ca.key','ca.srl','server.crt','server.key','server.csr','extensions.txt','mssql.conf','fixture.secret','api-config.json','pvh-api-migrator-input.json')
$apiId=$null;$apiName=$null;$apiImage=$null;$trustId=$null;$trustTag=$null;$trustCreated=$false;$trustRoot=$null;$apiPositive=$false;$apiCaNegative=$false;$apiSanNegative=$false;$schemaBefore=$null;$schemaAfter=$null;$apiSqlDiagnostic=$null;$schemaSessionVerified=$false;$schemaApplied=$false;$schemaProgress=$null;$helperManifestHash=$null;$efRuntimeReceipt=$null;$candidateFault='UNCLASSIFIED';
$stage='PREFLIGHT';$succeeded=$false;$clean=$true;$began=[DateTimeOffset]::UtcNow
$receipts=[System.Collections.Generic.List[object]]::new();$firstGuard=$null;$lastGuard=$null;$failureCode='UNCLASSIFIED';$guardOrdinal=0;$idleDiagnostic=$null;$tlsDiagnostic=$null;$identityDiagnostic=$null;$tlsLoginVerified=$false;$instanceIdentityVerified=$false;$endpointBindingVerified=$false;$endpointBindingSha256=$null;$endpointBinding=$null

function Invoke-Bounded([string]$Exe,[string[]]$Arguments,[string]$InputText='', [int]$Seconds=30){
    $info=[Diagnostics.ProcessStartInfo]::new()
    $info.FileName=$Exe;$info.UseShellExecute=$false;$info.CreateNoWindow=$true
    $info.RedirectStandardInput=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
    foreach($a in $Arguments){[void]$info.ArgumentList.Add($a)}
    $p=[Diagnostics.Process]::new();$p.StartInfo=$info
    try{
        if(!$p.Start()){throw 'Native start failed'}
        $outTask=$p.StandardOutput.ReadToEndAsync();$errTask=$p.StandardError.ReadToEndAsync()
        if($InputText){$p.StandardInput.Write($InputText)}
        $p.StandardInput.Close()
        if(!$p.WaitForExit($Seconds*1000)){
            try{$p.Kill($true);[void]$p.WaitForExit(3000)}catch{}
            throw 'Native bounded time exceeded'
        }
        if(!$outTask.Wait(3000) -or !$errTask.Wait(3000)){throw 'Native output timeout'}
        $out=$outTask.Result;$err=$errTask.Result
        if($out.Length -gt 32768 -or $err.Length -gt 32768){throw 'Native output exceeds bound'}
        return [pscustomobject]@{Code=$p.ExitCode;Output=$out.Trim();Error=$err.Trim()}
    }finally{$p.Dispose()}
}
function Dock([string[]]$Arguments,[string]$InputText='', [int]$Seconds=30){
    return Invoke-Bounded $docker (@('--context','desktop-linux')+$Arguments) $InputText $Seconds
}
function D([string[]]$Arguments,[string]$InputText='', [int]$Seconds=30){
    $r=Dock $Arguments $InputText $Seconds;if($r.Code -ne 0){throw 'Docker operation failed'};return $r.Output
}
function O([string[]]$Arguments){
    $r=Invoke-Bounded $openssl $Arguments '' 30;if($r.Code -ne 0){throw 'Certificate operation failed'}
}
function Assert-Deadline { if([DateTimeOffset]::UtcNow-$began -gt [timespan]::FromHours(2)){throw 'Fixture lifetime exceeded'} }
function Resource-Sample {
    $cpu=(Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'").PercentProcessorTime
    $mem=(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory
    $disk=(Get-PSDrive -Name ([IO.Path]::GetPathRoot($privateRoot).Substring(0,1)) -PSProvider FileSystem).Free
    $workers=@{};$actions=0
    foreach($item in @(Get-CimInstance Win32_Process)){
        if($item.ProcessId -eq $PID){continue}
        $name=$item.Name.ToLowerInvariant();$cmd=[string]$item.CommandLine
        if($name -notmatch '^(dotnet|msbuild|vbcscompiler|java|gradle|testhost|vstest.console|node|python|pythonw|pwsh|powershell|cmd)(\.exe)?$'){continue}
        $action=$cmd -match '(?i)(?:^|\s)(?:build|test|restore|publish|--test|--runInBand)(?:\s|$)|testhost|vstest|gradle|jest|vitest|tsc\.js|vite\.js|npm-cli\.js|pnpm\.cjs|graphify'
        $repo=$cmd -match '(?i)RAC-Viso|source[\\/]repos[\\/]RAC|stage02-forward|graphify'
        if(($name -match '^(dotnet|msbuild)' -and $cmd -match '(?i)[/-]nodemode(?::\d+)?(?:\s|$)' -and !$action -and !$repo) -or ($name -match '^vbcscompiler' -and !$action -and !$repo)){
            $p=Get-Process -Id $item.ProcessId -ErrorAction SilentlyContinue
            if(!$p -or $null -eq $p.CPU){$actions++;continue}
            $category=if($name -match '^vbcscompiler'){'VBCS'}else{'NODEMODE'};$workers[[string]$item.ProcessId]=[pscustomobject]@{CPU=[double]$p.CPU;Start=$p.StartTime.ToUniversalTime().Ticks;Category=$category};continue
        }
        if($name -match '^(dotnet|msbuild|vbcscompiler|java|gradle|testhost|vstest.console)' -or $action -or $repo){$actions++}
    }
    if($cpu -ge 80){throw 'CPU_HIGH'}
    if($mem -lt 8388608){throw 'RAM_LOW'}
    if($disk -lt 10GB){throw 'DISK_LOW'}
    if($actions -ne 0){throw 'ACTION_PRESENT'}
    return [pscustomobject]@{Cpu=$cpu;Free=$mem;Workers=$workers}
}
function Assert-Idle($a,$b){
    if($a.Workers.Count -ne $b.Workers.Count){throw 'IDLE_SET_CHANGED'}
    foreach($key in $a.Workers.Keys){
        if(!$b.Workers.ContainsKey($key) -or $b.Workers[$key].Start -ne $a.Workers[$key].Start){throw 'IDLE_CHANGED'}
        $diff=$b.Workers[$key].CPU-$a.Workers[$key].CPU
        if([double]::IsNaN($diff) -or [double]::IsInfinity($diff) -or $diff -lt 0 -or $diff -gt 0.1){throw 'IDLE_BUSY'}
    }
}
function Record-IdleFailure($a,$b,[string]$Checkpoint){
    # Diagnostics are best effort, never replace or suppress the actual guard failure.
    if($stage -cne 'ACQUIRE'){return}
    try{$script:idleDiagnostic=Get-PvhFixtureIdleDelta $a.Workers $b.Workers $script:guardOrdinal $Checkpoint}catch{$script:idleDiagnostic=$null}
}
function Guard([string]$Checkpoint='OTHER') {
    Assert-Deadline
    $script:guardOrdinal++
    $a=Resource-Sample;Start-Sleep -Seconds 2;$b=Resource-Sample
    try{Assert-Idle $a $b}catch{Record-IdleFailure $a $b $Checkpoint;throw}
    Start-Sleep -Seconds 2;$c=Resource-Sample
    try{Assert-Idle $b $c}catch{Record-IdleFailure $b $c $Checkpoint;throw}
    $observation=[pscustomobject]@{Cpu=@($a.Cpu,$b.Cpu,$c.Cpu);FreeKiB=@($a.Free,$b.Free,$c.Free);IdleWorkers=$c.Workers.Count;ActiveActions=0}
    if($null -eq $script:firstGuard){$script:firstGuard=$observation};$script:lastGuard=$observation
}
function IdOK([string]$id){return $id -cmatch '^[a-f0-9]{64}$' -and $id -cne ('0'*64)}
function Assert-Network {
    if(!(IdOK $networkId)){throw 'NETWORK_ID'}
    $x=D @('network','inspect','--format','{{.ID}}|{{.Name}}|{{.Internal}}|{{.Driver}}|{{index .Labels "pvh.sql.fixture"}}',$networkId)
    if($x -cne "$networkId|$($plan.Network)|true|bridge|$($plan.Run)"){throw 'NETWORK_OWNERSHIP'}
}
function Assert-Volume {
    if(!$volumeCreated){throw 'VOLUME_UNOWNED'}
    $x=D @('volume','inspect','--format','{{.Name}}|{{.Driver}}|{{index .Labels "pvh.sql.fixture"}}',$plan.Volume)
    if($x -cne "$($plan.Volume)|local|$($plan.Run)"){throw 'VOLUME_OWNERSHIP'}
}
function Assert-Container([string]$id,[string]$name,[bool]$withVolume,[bool]$attached=$false){
    if(!(IdOK $id)){throw 'CONTAINER_ID'}
    $x=D @('container','inspect','--format','{{.Id}}|{{.Name}}|{{.Image}}|{{index .Config.Labels "pvh.sql.fixture"}}|{{if index .HostConfig "Privileged"}}true{{else}}false{{end}}|{{if index .HostConfig "PublishAllPorts"}}true{{else}}false{{end}}|{{if index .HostConfig "Binds"}}{{len (index .HostConfig "Binds")}}{{else}}0{{end}}|{{if index .HostConfig "PortBindings"}}{{len (index .HostConfig "PortBindings")}}{{else}}0{{end}}|{{.HostConfig.Memory}}|{{.HostConfig.NanoCpus}}',$id)
    $memory=if($withVolume){3221225472}else{536870912};$cpu=if($withVolume){1000000000}else{500000000}
    if($x -cne "$id|/$name|$SqlImageId|$($plan.Run)|false|false|0|0|$memory|$cpu"){throw 'CONTAINER_OWNERSHIP'}
    $m=D @('container','inspect','--format','{{range .Mounts}}{{.Type}}:{{.Name}}:{{.Destination}};{{end}}',$id)
    $want=if($withVolume){"volume:$($plan.Volume):/var/opt/mssql;"}else{''}
    if($m -cne $want){throw 'CONTAINER_MOUNT'}
    $net=D @('container','inspect','--format','{{len .NetworkSettings.Networks}}|{{range $k,$v := .NetworkSettings.Networks}}{{$k}}|{{$v.NetworkID}}{{end}}',$id)
    $mode=D @('container','inspect','--format','{{.HostConfig.NetworkMode}}',$id)
    if($mode -cne $networkId -and $mode -cne $plan.Network){throw 'CONTAINER_NETWORK_MODE'}
    if($net -cne "1|$($plan.Network)|$networkId" -and ($attached -or $net -cne "1|$($plan.Network)|")){throw 'CONTAINER_NETWORK'}
}
function Assert-OwnedEffects {
    Guard 'ACQUIRE_EFFECTS';Assert-Network;Assert-Volume;Assert-Container $sqlId $plan.Server $true $true
    Assert-Container $clientId $plan.Client $false $true
    $members=@((D @('network','inspect','--format','{{range $k,$v := .Containers}}{{$k}}{{println}}{{end}}',$networkId)) -split '\r?\n' | Where-Object {$_})
    if($members.Count -ne 2 -or $sqlId -cnotin $members -or $clientId -cnotin $members){throw 'NETWORK_MEMBERSHIP'}
    $consumers=@((D @('ps','-a','--filter',"volume=$($plan.Volume)",'--no-trunc','--format','{{.ID}}')) -split '\r?\n' | Where-Object{$_})
    if($consumers.Count -ne 1 -or $consumers[0] -cne $sqlId){throw 'VOLUME_CONSUMERS'}
}
function Read-EndpointBinding {
    # Explicit selected metadata only, never docker inspect JSON with environment secrets.
    $enableIPv6=D @('network','inspect','--format','{{.EnableIPv6}}',$networkId)
    if($enableIPv6 -cne 'false'){throw 'ENDPOINT_IPV6_NETWORK'}
    $ipam=(D @('network','inspect','--format','{{range .IPAM.Config}}{{.Subnet}}|{{.Gateway}}{{println}}{{end}}',$networkId))
    if($ipam.Length -gt 256 -or $ipam -cnotmatch '^([^|\r\n]+)\|([^|\r\n]+)$'){throw 'ENDPOINT_IPAM'}
    $subnet=$Matches[1];$gateway=$Matches[2]
    $memberText=D @('network','inspect','--format','{{range $k,$v := .Containers}}{{$k}}|{{$v.EndpointID}}|{{$v.IPv4Address}}|{{json $v.IPv6Address}}{{println}}{{end}}',$networkId)
    if($memberText.Length -gt 1024){throw 'ENDPOINT_MEMBERS'}
    $members=@($memberText -split '\r?\n')
    if($members.Count -ne 2){throw 'ENDPOINT_MEMBERS'}
    $observed=@{}
    foreach($line in $members){$parts=$line.Split('|');if($parts.Count -ne 4 -or $parts[0] -cnotin @($sqlId,$clientId) -or $observed.ContainsKey($parts[0])){throw 'ENDPOINT_MEMBERS'};$observed[$parts[0]]=@($parts[1],$parts[2],$parts[3])}
    if($observed.Count -ne 2){throw 'ENDPOINT_MEMBERS'}
    $records=@{}
    foreach($id in @($sqlId,$clientId)){
        $hostName=D @('container','inspect','--format','{{.Config.Hostname}}',$id)
        $record=D @('container','inspect','--format','{{range $k,$v := .NetworkSettings.Networks}}{{$k}}|{{$v.NetworkID}}|{{$v.EndpointID}}|{{$v.IPAddress}}|{{$v.IPPrefixLen}}|{{json $v.Gateway}}|{{range $v.Aliases}}{{.}};{{end}}|{{json $v.GlobalIPv6Address}}|{{json $v.GlobalIPv6PrefixLen}}|{{json $v.IPv6Gateway}}|{{json (index $v "IPAMConfig")}}{{println}}{{end}}',$id)
        if($record.Length -gt 1024 -or $record -match '[\r\n]'){throw 'ENDPOINT_RECORD'}
        $parts=$record.Split('|')
        if($parts.Count -ne 11 -or $parts[0] -cne $plan.Network -or $parts[4] -cnotmatch '^[1-9][0-9]?$' -or !$parts[6].EndsWith(';')){throw 'ENDPOINT_RECORD'}
        $aliases=@($parts[6].Substring(0,$parts[6].Length-1).Split(';'))
        $records[$id]=@{Host=$hostName;Network=$parts[1];Endpoint=$parts[2];Ip=$parts[3];Prefix=[int]$parts[4];Gateway=$parts[5];Aliases=$aliases;GlobalIPv6=$parts[7];GlobalIPv6Prefix=$parts[8];IPv6Gateway=$parts[9];IpamJson=$parts[10]}
    }
    $s=$records[$sqlId];$c=$records[$clientId]
    New-PvhFixtureEndpointBinding -Plan $plan -PlanSha256 $planHash -NetworkId $networkId -SqlId $sqlId -ClientId $clientId -SqlHost $s.Host -ClientHost $c.Host -Subnet $subnet -Gateway $gateway -SqlIp $s.Ip -ClientIp $c.Ip -SqlPrefix $s.Prefix -ClientPrefix $c.Prefix -NetworkSqlCidr $observed[$sqlId][1] -NetworkClientCidr $observed[$clientId][1] -SqlEndpointId $s.Endpoint -ClientEndpointId $c.Endpoint -NetworkSqlEndpointId $observed[$sqlId][0] -NetworkClientEndpointId $observed[$clientId][0] -SqlNetworkId $s.Network -ClientNetworkId $c.Network -SqlGateway $s.Gateway -ClientGateway $c.Gateway -SqlAliases $s.Aliases -ClientAliases $c.Aliases -NetworkEnableIPv6 $enableIPv6 -SqlGlobalIPv6 $s.GlobalIPv6 -ClientGlobalIPv6 $c.GlobalIPv6 -SqlMemberIPv6 $observed[$sqlId][2] -ClientMemberIPv6 $observed[$clientId][2] -SqlGlobalIPv6Prefix $s.GlobalIPv6Prefix -ClientGlobalIPv6Prefix $c.GlobalIPv6Prefix -SqlIPv6Gateway $s.IPv6Gateway -ClientIPv6Gateway $c.IPv6Gateway -SqlIpamJson $s.IpamJson -ClientIpamJson $c.IpamJson
}
function Assert-EndpointBinding {
    try{
        if(!$endpointBindingVerified -or [string]::IsNullOrEmpty($endpointBindingSha256)){throw 'ENDPOINT_BINDING'}
        $fresh=Read-EndpointBinding
        if($fresh.BindingSha256 -cne $endpointBindingSha256){throw 'ENDPOINT_BINDING_CHANGED'}
    }catch{$script:endpointBindingVerified=$false;throw 'ENDPOINT_BINDING_CHANGED'}
}
function Assert-Effects {
    try{Assert-OwnedEffects;Assert-EndpointBinding}catch{$script:endpointBindingVerified=$false;throw}
}
function Assert-PrivateDir {
    if(!$privateCreated -or ![IO.Directory]::Exists($privateDir)){throw 'PRIVATE_DIR'}
    $actual=(Get-Item -LiteralPath $privateDir -Force).FullName
    if($actual -cne $privateDir -or [IO.Path]::GetDirectoryName($actual) -cne $privateRoot -or
       [IO.Path]::GetFileName($actual) -cne ('PVH-SqlFixture-'+$plan.Run)){throw 'PRIVATE_PATH'}
    $cursor=Get-Item -LiteralPath $privateDir -Force
    while($cursor){
        if($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'PRIVATE_REPARSE'}
        $cursor=$cursor.Parent
    }
    $acl=Get-Acl -LiteralPath $privateDir
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $rules=@($acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier]))
    if(!$acl.AreAccessRulesProtected -or $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $sid -or $rules.Count -ne 1 -or $rules[0].IdentityReference.Value -cne $sid -or
       $rules[0].AccessControlType -ne [Security.AccessControl.AccessControlType]::Allow -or
       ($rules[0].FileSystemRights -band [Security.AccessControl.FileSystemRights]::FullControl) -ne [Security.AccessControl.FileSystemRights]::FullControl){throw 'PRIVATE_ACL'}
}
function PathOf([string]$Name){if($Name -cnotin $privateNames){throw 'PRIVATE_NAME'};Assert-PrivateDir;return Join-Path $privateDir $Name}
function Assert-PrivateFile([string]$Path){
    Assert-PrivateDir
    $f=Get-Item -LiteralPath $Path -Force
    if($f.PSIsContainer -or $f.FullName -cne $Path -or $f.DirectoryName -cne $privateDir -or $f.Name -cnotin $privateNames -or
       ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $f.LinkType){throw 'PRIVATE_FILE'}
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $rules=@((Get-Acl -LiteralPath $Path).GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier]))
    if($rules.Count -ne 1 -or $rules[0].IdentityReference.Value -cne $sid -or
       $rules[0].AccessControlType -ne [Security.AccessControl.AccessControlType]::Allow){throw 'PRIVATE_FILE_ACL'}
}
function Assert-Removed([string]$Kind,[string]$Id){
    $r=Dock @($Kind,'inspect','--format','{{.Name}}',$Id)
    if($r.Code -eq 0 -or ($r.Output+$r.Error) -notmatch '(?i)no such (container|object|volume|network)|network .+ not found'){throw 'REMOVAL_UNCONFIRMED'}
}
function Sql([string]$Endpoint,[string]$Database,[string]$Batch,[bool]$Header=$false,[int]$Seconds=60){
    if($Endpoint -cnotin @($plan.Endpoint,$plan.WrongEndpoint) -or $Database -cnotin @('master',$plan.Source,$plan.Destination)){throw 'SQL_TARGET'}
    # Password read inside isolated client only; never docker env/config or argv.
    $sh='set -eu; test -f /tmp/pvh-fixture.secret; export SQLCMDPASSWORD="$(cat /tmp/pvh-fixture.secret)"; exec /opt/mssql-tools18/bin/sqlcmd "$@"'
    $a=@('exec','-i',$clientId,'/bin/sh','-c',$sh,'sh','-S',$Endpoint,'-U','sa','-d',$Database,'-N','-b','-r','1','-l','5','-t',([string]$Seconds),'-W','-s','|','-w','65535')
    if(!$Header){$a+=@('-h','-1')}
    return Dock $a ($Batch+[Environment]::NewLine+'GO'+[Environment]::NewLine) ($Seconds+10)
}
function Require-Sql([string]$Database,[string]$Batch,[string]$Marker,[int]$Seconds=60){
    Assert-Effects
    $r=Sql $plan.Endpoint $Database $Batch $false $Seconds
    if($r.Code -ne 0 -or $r.Output.Trim() -cne $Marker){throw 'SQL_MARKER_FAILED'}
}
function Artifact {
    Assert-Effects
    $sh='set -eu; f="$1"; test -f "$f"; test ! -L "$f"; test "$(stat -c %h "$f")" = 1; test "$(stat -c %a "$f")" = 600; test "$(stat -c %a "$(dirname "$f")")" = 700; h="$(sha256sum "$f")"; printf "PVH_ARTIFACT|%s|%s\n" "${h%% *}" "$(stat -c %s "$f")"'
    $r=D @('exec',$sqlId,'/bin/sh','-c',$sh,'sh',$plan.Backup)
    return Read-PvhFixtureArtifact @($r -split '\r?\n')
}
function Match-Artifact($a,$b){if($a.Hash -cne $b.Hash -or $a.Bytes -ne $b.Bytes){throw 'ARTIFACT_CHANGED'}}
function Read-SourceFingerprint([string]$Database,[string]$Data,[string]$Log){
    Assert-Effects
    $batch=@"
SET NOCOUNT ON;
IF DB_NAME()<>N'$Database' THROW 51000,'Fixture database mismatch',1;
IF (SELECT COUNT(*) FROM sys.database_files)<>2 OR NOT EXISTS(SELECT 1 FROM sys.database_files WHERE name=N'pvh_fixture_data' AND physical_name=N'$Data' AND type=0) OR NOT EXISTS(SELECT 1 FROM sys.database_files WHERE name=N'pvh_fixture_log' AND physical_name=N'$Log' AND type=1) THROW 51000,'Fixture file identity mismatch',1;
IF (SELECT COUNT(*) FROM dbo.PvhFixture)<>1 OR NOT EXISTS(SELECT 1 FROM dbo.PvhFixture WHERE RunId=N'$($plan.Run)' AND SourceId=N'$($plan.SourceId)' AND Sentinel=42) THROW 51000,'Fixture marker mismatch',1;
IF (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory)<>1 OR NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261226000000_Fixture' AND ProductVersion=N'10.0.0') THROW 51000,'Fixture ledger mismatch',1;
DECLARE @schema nvarchar(max) = (SELECT STRING_AGG(CONVERT(nvarchar(max),CONCAT(OBJECT_NAME(object_id),N':',column_id,N':',name,N':',system_type_id,N':',max_length,N':',is_nullable)),N'|') WITHIN GROUP(ORDER BY OBJECT_NAME(object_id),column_id) FROM sys.columns WHERE object_id IN (OBJECT_ID(N'dbo.PvhFixture'),OBJECT_ID(N'dbo.__EFMigrationsHistory')));
IF @schema IS NULL THROW 51000,'Fixture schema mismatch',1;
SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',CONCAT(@schema,N'|$($plan.Run)|$($plan.SourceId)|42|20261226000000_Fixture|10.0.0')),2);
"@
    $r=Sql $plan.Endpoint $Database $batch
    if($r.Code -ne 0 -or $r.Output -cnotmatch '^[A-F0-9]{64}$'){throw 'FINGERPRINT_FAILED'}
    return $r.Output
}
function Receipt([string]$Phase,[string]$Hash='', [long]$Bytes=0,[string]$Schema=''){
    $expected=@('SOURCE_ID','NEW_BACKUP_CHECKSUM','VERIFYONLY_CHECKSUM','RESTORE_DISTINCT','INTEGRITY_SCHEMA','ROLLBACK_CLEANUP')
    if($receipts.Count -ge $expected.Count -or $Phase -cne $expected[$receipts.Count]){throw 'RECEIPT_ORDER'}
    $now=[DateTimeOffset]::UtcNow
    if($receipts.Count -gt 0 -and $now -le $receipts[$receipts.Count-1].ObservedUtc){throw 'RECEIPT_TIME'}
    $i=$receipts.Count
    $receipts.Add([pscustomobject]@{
        Phase=$Phase;ReceiptId=[guid]::NewGuid().ToString('D');PlanSha256=$planHash;EndpointBindingSha256=$endpointBindingSha256
        RunId=$plan.Run;SourceId=$plan.SourceId;TargetId=$plan.DestinationId;BackupPath=$plan.Backup
        ObservedUtc=$now;Succeeded=$true;TlsChainValidated=$true;TlsNameValidated=$true
        CaSha256=$caHash;CertificateDnsName=$plan.Endpoint
        ArtifactSha256=if($Hash){$Hash}else{$null};ArtifactBytes=if($Bytes){$Bytes}else{$null}
        SchemaSha256=if($Schema){$Schema}else{$null};ChecksumVerified=($i -in 1,2)
        NewProtectedArtifact=($i -eq 1);DestinationWasAbsent=($i -eq 3)
        IntegrityVerified=($i -eq 4);CleanupVerified=($i -eq 5);SourcePreserved=($i -eq 5)
    })
}
try{
    if(!(Test-Path -LiteralPath $docker -PathType Leaf) -or !(Test-Path -LiteralPath $openssl -PathType Leaf)){throw 'TOOL_MISSING'}
    if($env:DOCKER_HOST -or $env:DOCKER_CONTEXT){throw 'DOCKER_OVERRIDE'}
    $ctx=Invoke-Bounded $docker @('context','show');if($ctx.Code -ne 0){throw 'CONTEXT'}
    $ep=Invoke-Bounded $docker @('context','inspect','desktop-linux','--format','{{.Endpoints.docker.Host}}');if($ep.Code -ne 0 -or !(Test-PvhFixtureEngineEndpoint $ctx.Output $ep.Output '' '')){throw 'CONTEXT'}
    Guard
    $null=D @('version','--format','{{.Server.Version}}')
    $image=D @('image','inspect','--format','{{.Id}}|{{.Os}}|{{.Architecture}}|{{if index .Config "Volumes"}}{{len (index .Config "Volumes")}}{{else}}0{{end}}',$SqlImageId)
    if($image -cne "$SqlImageId|linux|amd64|0"){throw 'IMAGE_MISMATCH'}
    # Pin must be reviewed as the already cached official SQL Server 2022 image.
    $stage='PRIVATE_CA'
    if(Test-Path -LiteralPath $privateDir){throw 'PRIVATE_EXISTS'}
    $null=New-Item -ItemType Directory -Path $privateDir;$privateCreated=$true
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User
    $acl=[Security.AccessControl.DirectorySecurity]::new();$acl.SetAccessRuleProtection($true,$false);$acl.SetOwner($sid)
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    Set-Acl -LiteralPath $privateDir -AclObject $acl;Assert-PrivateDir
    $ca=PathOf 'ca.crt';$caKey=PathOf 'ca.key';$crt=PathOf 'server.crt';$key=PathOf 'server.key';$csr=PathOf 'server.csr';$ext=PathOf 'extensions.txt'
    O @('req','-x509','-newkey','rsa:2048','-nodes','-keyout',$caKey,'-out',$ca,'-days','1','-subj','/CN=PVH Fixture CA','-addext','basicConstraints=critical,CA:TRUE','-addext','keyUsage=critical,keyCertSign,cRLSign')
    O @('req','-newkey','rsa:2048','-nodes','-keyout',$key,'-out',$csr,'-subj',"/CN=$($plan.Endpoint)")
    [IO.File]::WriteAllLines($ext,@('basicConstraints=critical,CA:FALSE','keyUsage=critical,digitalSignature,keyEncipherment','extendedKeyUsage=serverAuth',"subjectAltName=DNS:$($plan.Endpoint)"),[Text.Encoding]::ASCII)
    O @('x509','-req','-in',$csr,'-CA',$ca,'-CAkey',$caKey,'-CAcreateserial','-out',$crt,'-days','1','-extfile',$ext)
    foreach($f in @($ca,$caKey,$crt,$key,$csr,$ext)){Assert-PrivateFile $f}
    O @('verify','-CAfile',$ca,'-verify_hostname',$plan.Endpoint,$crt)
    $wrongCert=Invoke-Bounded $openssl @('verify','-CAfile',$ca,'-verify_hostname',$plan.WrongEndpoint,$crt)
    if($wrongCert.Code -eq 0 -or ($wrongCert.Output+$wrongCert.Error) -notmatch '(?i)hostname mismatch'){throw 'CERT_SAN_NEGATIVE'}
    $caHash=(Get-FileHash -LiteralPath $ca -Algorithm SHA256).Hash
    $planCanonical=@('PVH-SQL-FIXTURE-PLAN-V2',$plan.Run,$plan.SourceId,$plan.DestinationId,$plan.MachineHost,$plan.ClientHost,$plan.Endpoint,$plan.WrongEndpoint,$plan.Source,$plan.Destination,$plan.Backup,'Mandatory','false',$caHash,$began.UtcTicks.ToString([Globalization.CultureInfo]::InvariantCulture)) -join '|'
    $planHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($planCanonical)))
    $conf=PathOf 'mssql.conf'
    [IO.File]::WriteAllLines($conf,@('[network]','forceencryption = 1','tlscert = /var/opt/mssql/server.crt','tlskey = /var/opt/mssql/server.key','tlsprotocols = 1.2'),[Text.Encoding]::ASCII)
    $secret=PathOf 'fixture.secret';$secretValue='Pvh!9a'+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    [IO.File]::WriteAllText($secret,$secretValue,[Text.Encoding]::ASCII);$secretValue=$null
    Assert-PrivateFile $secret;Assert-PrivateFile $conf
    $stage='ACQUIRE'
    Guard 'ACQUIRE_NETWORK';$acquisitionAmbiguous=$true;$networkId=D @('network','create','--internal','--label',$ownerLabel,$plan.Network);$acquisitionAmbiguous=$false;Assert-Network
    # GUID names are generated internally. Refuse a pre-existing volume rather than
    # letting docker volume create silently return an existing one.
    $probe=Dock @('volume','inspect','--format','{{.Name}}',$plan.Volume)
    if($probe.Code -eq 0 -or ($probe.Output+$probe.Error) -notmatch '(?i)no such volume'){throw 'VOLUME_PREEXISTS_OR_UNKNOWN'}
    Guard 'ACQUIRE_VOLUME';$acquisitionAmbiguous=$true;$vol=D @('volume','create','--label',$ownerLabel,$plan.Volume)
    if($vol -cne $plan.Volume){throw 'VOLUME_CREATE'};$volumeCreated=$true;$acquisitionAmbiguous=$false;Assert-Volume
    $boot='set -eu; umask 077; chmod 600 /tmp/pvh-fixture.secret; export MSSQL_SA_PASSWORD="$(cat /tmp/pvh-fixture.secret)"; rm /tmp/pvh-fixture.secret; mkdir -p /var/opt/mssql/data /var/opt/mssql/backup; chown -R mssql:mssql /var/opt/mssql; chmod 700 /var/opt/mssql/backup; chmod 600 /var/opt/mssql/server.key; exec su -s /bin/sh -c /opt/mssql/bin/sqlservr mssql'
    Guard 'ACQUIRE_SQL';$acquisitionAmbiguous=$true;$sqlId=D @('create','--pull','never','--label',$ownerLabel,'--name',$plan.Server,'--hostname',$plan.MachineHost,'--network',$networkId,'--network-alias',$plan.Endpoint,'--network-alias',$plan.WrongEndpoint,'--dns','127.0.0.1','--memory','3g','--cpus','1','--mount',"type=volume,source=$($plan.Volume),target=/var/opt/mssql",'--user','0','-e','ACCEPT_EULA=Y','-e','MSSQL_PID=Developer','--entrypoint','/bin/sh',$SqlImageId,'-c',$boot)
    $acquisitionAmbiguous=$false;Assert-Container $sqlId $plan.Server $true
    Guard 'ACQUIRE_CLIENT';$acquisitionAmbiguous=$true;$clientId=D @('create','--pull','never','--label',$ownerLabel,'--name',$plan.Client,'--hostname',$plan.ClientHost,'--network-alias',$plan.ClientHost,'--network',$networkId,'--dns','127.0.0.1','--memory','512m','--cpus','0.5','--user','0','--entrypoint','/bin/sh',$SqlImageId,'-c','set -eu; chmod 600 /tmp/pvh-fixture.secret; exec sleep infinity')
    $acquisitionAmbiguous=$false;Assert-Container $clientId $plan.Client $false
    foreach($pair in @(@($crt,"$($sqlId):/var/opt/mssql/server.crt"),@($key,"$($sqlId):/var/opt/mssql/server.key"),@($conf,"$($sqlId):/var/opt/mssql/mssql.conf"),@($secret,"$($sqlId):/tmp/pvh-fixture.secret"),@($secret,"$($clientId):/tmp/pvh-fixture.secret"),@($ca,"$($clientId):/tmp/pvh-ca.crt"))){
        Guard 'ACQUIRE_COPY';Assert-PrivateFile $pair[0];Assert-Network;Assert-Volume;Assert-Container $sqlId $plan.Server $true;Assert-Container $clientId $plan.Client $false
        $null=D @('cp',$pair[0],$pair[1])
    }
    Guard 'ACQUIRE_START_SQL';$null=D @('start',$sqlId);Guard 'ACQUIRE_START_CLIENT';$null=D @('start',$clientId)
    Assert-OwnedEffects
    $endpointBinding=Read-EndpointBinding
    $endpointBindingSha256=$endpointBinding.BindingSha256
    $endpointBindingVerified=$true
    # No SQL command is attempted with certificate trust bypass.
    $stage='TLS_UNKNOWN_CA';$probeBatch="SET NOCOUNT ON; IF DB_NAME()<>N'master' OR CONVERT(int,SERVERPROPERTY('ProductMajorVersion'))<>16 OR CONVERT(nvarchar(128),SERVERPROPERTY('MachineName')) COLLATE Latin1_General_100_BIN2 <> N'$($plan.Endpoint)' THROW 51000,'Fixture instance mismatch',1; SELECT 'PVH_FIXTURE_TLS_OK';"
    $tlsRejected=$false
    for($i=0;$i -lt 12;$i++){
        Assert-Effects;$r=Sql $plan.Endpoint 'master' $probeBatch $false 5
        $tlsDiagnostic=Get-PvhFixtureTlsDiagnostic 'TLS_UNKNOWN_CA' $r.Code ($r.Output+[Environment]::NewLine+$r.Error);$kind=$tlsDiagnostic.Category
        if($kind -eq 'CERTIFICATE_REJECTED_CA'){$tlsRejected=$true;break}
        if($kind -ne 'STARTUP_ONLY'){throw 'UNEXPECTED_TLS_NEGATIVE'};Start-Sleep -Seconds 5
    }
    if(!$tlsRejected){throw 'TLS_STARTUP_TIMEOUT'}
    $stage='TLS_WRONG_SAN';Assert-Effects
    $null=D @('exec',$clientId,'/bin/sh','-c','set -eu; cp /tmp/pvh-ca.crt /usr/local/share/ca-certificates/pvh-fixture.crt; update-ca-certificates >/dev/null; test -x /opt/mssql-tools18/bin/sqlcmd')
    Assert-Effects;$r=Sql $plan.WrongEndpoint 'master' $probeBatch $false 5
    $tlsDiagnostic=Get-PvhFixtureTlsDiagnostic 'TLS_WRONG_SAN' $r.Code ($r.Output+[Environment]::NewLine+$r.Error);if($tlsDiagnostic.Category -ne 'CERTIFICATE_REJECTED_NAME'){throw 'WRONG_SAN_NOT_REJECTED'}
    $stage='TLS_TRUSTED';Assert-Effects
    $tlsLoginBatch="SET NOCOUNT ON; SELECT 'PVH_FIXTURE_TLS_OK';"
    $r=Sql $plan.Endpoint 'master' $tlsLoginBatch $false 5
    $tlsDiagnostic=Get-PvhFixtureTlsDiagnostic 'TLS_TRUSTED' $r.Code ($r.Output+[Environment]::NewLine+$r.Error);if($tlsDiagnostic.Category -ne 'ACCEPTED' -or !(Test-PvhFixturePositiveMarker $r.Code $r.Output $r.Error 'PVH_FIXTURE_TLS_OK')){throw 'TRUSTED_TLS_FAILED'}
    $tlsLoginVerified=$true
    $stage='TLS_IDENTITY';Assert-Effects
    $identityBatch=@"
SET NOCOUNT ON;
IF DB_NAME() IS NULL OR DATALENGTH(DB_NAME())<>DATALENGTH(N'master') OR DB_NAME() COLLATE Latin1_General_100_BIN2 <> N'master' THROW 51001,'PVH_FIXTURE_IDENTITY_DB',1;
DECLARE @major int=TRY_CONVERT(int,SERVERPROPERTY('ProductMajorVersion'));
IF @major IS NULL OR @major<>16 THROW 51002,'PVH_FIXTURE_IDENTITY_VERSION',1;
DECLARE @transport nvarchar(40)=CONVERT(nvarchar(40),CONNECTIONPROPERTY('net_transport'));
IF @transport IS NULL OR DATALENGTH(@transport)<>DATALENGTH(N'TCP') OR @transport COLLATE Latin1_General_100_BIN2 <> N'TCP' THROW 51004,'PVH_FIXTURE_IDENTITY_TRANSPORT',1;
DECLARE @auth nvarchar(40)=CONVERT(nvarchar(40),CONNECTIONPROPERTY('auth_scheme'));
IF @auth IS NULL OR DATALENGTH(@auth)<>DATALENGTH(N'SQL') OR @auth COLLATE Latin1_General_100_BIN2 <> N'SQL' THROW 51005,'PVH_FIXTURE_IDENTITY_AUTH_SCHEME',1;
DECLARE @localIp nvarchar(48)=CONVERT(nvarchar(48),CONNECTIONPROPERTY('local_net_address'));
IF @localIp IS NULL OR DATALENGTH(@localIp)<>DATALENGTH(N'$($endpointBinding.SqlIp)') OR @localIp COLLATE Latin1_General_100_BIN2 <> N'$($endpointBinding.SqlIp)' THROW 51006,'PVH_FIXTURE_IDENTITY_SERVER_IP',1;
DECLARE @clientIp nvarchar(48)=CONVERT(nvarchar(48),CONNECTIONPROPERTY('client_net_address'));
IF @clientIp IS NULL OR DATALENGTH(@clientIp)<>DATALENGTH(N'$($endpointBinding.ClientIp)') OR @clientIp COLLATE Latin1_General_100_BIN2 <> N'$($endpointBinding.ClientIp)' THROW 51007,'PVH_FIXTURE_IDENTITY_CLIENT_IP',1;
DECLARE @port int=TRY_CONVERT(int,CONNECTIONPROPERTY('local_tcp_port'));
IF @port IS NULL OR @port<>1433 THROW 51008,'PVH_FIXTURE_IDENTITY_PORT',1;
IF (SELECT COUNT(*) FROM sys.dm_exec_connections WHERE session_id=@@SPID)<>1 OR
   (SELECT COUNT(*) FROM sys.dm_exec_connections WHERE session_id=@@SPID AND encrypt_option IS NOT NULL AND DATALENGTH(CONVERT(nvarchar(40),encrypt_option))=DATALENGTH(N'TRUE') AND CONVERT(nvarchar(40),encrypt_option) COLLATE Latin1_General_100_BIN2=N'TRUE')<>1 THROW 51009,'PVH_FIXTURE_IDENTITY_ENCRYPTION',1;
SELECT 'PVH_FIXTURE_IDENTITY_OK';
"@
    $r=Sql $plan.Endpoint 'master' $identityBatch $false 5
    $identityDiagnostic=Get-PvhFixtureIdentityDiagnostic $r.Code ($r.Output+[Environment]::NewLine+$r.Error)
    if($identityDiagnostic.Category -ne 'ACCEPTED' -or !(Test-PvhFixturePositiveMarker $r.Code $r.Output $r.Error 'PVH_FIXTURE_IDENTITY_OK')){throw 'IDENTITY_FAILED'}
    $instanceIdentityVerified=$true
    if(!$tlsLoginVerified -or !$instanceIdentityVerified -or !$endpointBindingVerified){throw 'IDENTITY_GATE'}
    $stage='SOURCE_ID'
    Assert-Effects;$null=D @('exec',$sqlId,'/bin/sh','-c','set -eu; for f in "$@"; do test ! -e "$f"; test ! -L "$f"; done','sh',$plan.SourceData,$plan.SourceLog)
    $sourceSql=@"
SET NOCOUNT ON;
IF DB_NAME()<>N'master' OR DB_ID(N'$($plan.Source)') IS NOT NULL OR DB_ID(N'$($plan.Destination)') IS NOT NULL THROW 51000,'Fixture target exists',1;
GO
CREATE DATABASE [$($plan.Source)] ON PRIMARY (NAME=N'pvh_fixture_data', FILENAME=N'$($plan.SourceData)') LOG ON (NAME=N'pvh_fixture_log', FILENAME=N'$($plan.SourceLog)');
GO
SELECT 'SOURCE_CREATED';
"@
    Require-Sql 'master' $sourceSql 'SOURCE_CREATED'
    # Actual EF runtime fixture: deliberately stop before the last migration.
    $stage='EF_HELPER_PUBLISH_PIN'
    $schemaPath='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Api-Build-aa7fcb6\fixture-schema.sql'
    if((Get-Item -LiteralPath $schemaPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'SCHEMA_REPARSE'}
    if((Get-FileHash -LiteralPath $schemaPath).Hash -cne $ExpectedSchemaSha256){throw 'SCHEMA_PIN'}
    $helperPublish='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-EF-MigrationHelperIdentityV2-aa7fcb6\publish'
    $publishedRoot=Get-Item -LiteralPath $helperPublish -Force
    if($publishedRoot.FullName -cne $helperPublish -or !$publishedRoot.PSIsContainer -or ($publishedRoot.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'HELPER_PUBLISH_PATH'}
    $entries=@(Get-ChildItem -LiteralPath $helperPublish -Recurse -Force)
    if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'HELPER_PUBLISH_REPARSE'}
    $files=@($entries|Where-Object {!$_.PSIsContainer});$records=@()
    foreach($file in $files){
      $rel=[IO.Path]::GetRelativePath($helperPublish,$file.FullName).Replace('\','/')
      if($rel -cnotmatch '^[A-Za-z0-9_.+/-]+$' -or $file.Extension.ToLowerInvariant() -cnotin @('.dll','.pdb','.json','.so','.dylib') -or
         ($file.Extension -ieq '.json' -and $rel -cnotin @('PvhApiTlsMigrationFixture.deps.json','PvhApiTlsMigrationFixture.runtimeconfig.json')) -or
         $file.Name -match '(?i)appsettings|secret|credential|\.env'){throw 'HELPER_PUBLISH_CONTENT'}
      $records+=($rel+'|'+$file.Length+'|'+(Get-FileHash -LiteralPath $file.FullName).Hash)
    }
    [Array]::Sort($records,[StringComparer]::Ordinal)
    $helperManifestHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($records -join "`n")))
    if($records.Count -ne 69 -or $helperManifestHash -cne '633ECF46E90216F10E0D2FF84D4F897B4CEE548A81CFC92ACFD8E1ACA14D631E'){throw 'HELPER_MANIFEST_PIN'}
    $required=@{'PvhApiTlsMigrationFixture.dll'='7931555143B9F965CA60FADEA17925BB86869AEC1FCCA5EF35570C6404773335';
      'PvhApiTlsMigrationFixture.deps.json'='F61710072199058D018C3A105BEF333DD7C4865F7DD708C7749179261E6AADEF';
      'PvhApiTlsMigrationFixture.runtimeconfig.json'='8CFBA0672DBFCED94E75AB40BC1BCF26868DFCE981AA96FC1739BDB81478E2CA';
      'PVHSAUDE.Infra.Data.dll'='73D197A6CDC133433284EEB86B6A9833F8DEEF5D2C6AC0770E25012EE1A3E187';
      'Microsoft.EntityFrameworkCore.dll'='9CF183ABFFC9D6920E8366B75AF8388BC502FEBAAA0E3D9FE41A4906A68D3065';
      'Microsoft.EntityFrameworkCore.SqlServer.dll'='6E7CBCA634981DD72696EF3C4EBAB9F3C1A4F27919B14772E80179DBFFA8AB5A';
      'Microsoft.Data.SqlClient.dll'='EA23109D4D4ECFD1CBCE54F04630A98201C6E565F989F3A3556D25552139AB96'}
    foreach($name in $required.Keys){$f=Join-Path $helperPublish $name;if(!(Test-Path -LiteralPath $f -PathType Leaf) -or (Get-FileHash -LiteralPath $f).Hash -cne $required[$name]){throw 'HELPER_ASSEMBLY_PIN'}}
    $stage='API_TRUST_BUILD'
    if($BaseApiImageId -cnotmatch '^sha256:[a-f0-9]{64}$' -or $BaseApiImageTag -cne 'pvh-tls-api-base:aa7fcb6'){throw 'API_IMAGE_PIN'}
    $apiBaseActual=D @('image','inspect','--format','{{.Id}}|{{.Os}}|{{.Architecture}}|{{if index .Config "User"}}{{index .Config "User"}}{{end}}|{{index .Config.Labels "pvh.tls.api.base"}}',$BaseApiImageTag)
    if($apiBaseActual -cne "$BaseApiImageId|linux|amd64||aa7fcb6bfac3538f563e4ceeab94682e37834fd4"){throw 'API_IMAGE_IDENTITY'}
    $trustRoot=Join-Path 'C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Api-Build-aa7fcb6' ('trust-'+$plan.Run)
    if(Test-Path -LiteralPath $trustRoot){throw 'API_TRUST_CONTEXT_EXISTS'}
    $null=New-Item -ItemType Directory -Path $trustRoot
    $trustCreated=$true
    $template='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Maintenance-Plan-20261226\Dockerfile.trust-candidate.INERT'
    if((Get-FileHash -LiteralPath $template).Hash -cne 'F90E1692F085974BAC07B80325740705A22C6B7B06FD7ACC0087AACE6EB46788'){throw 'TRUST_TEMPLATE_PIN'}
    Copy-Item -LiteralPath $template -Destination (Join-Path $trustRoot 'Dockerfile')
    Copy-Item -LiteralPath $ca -Destination (Join-Path $trustRoot 'pvh-sql-ca.crt')
    if(@(Get-ChildItem -LiteralPath $trustRoot -Force).Count -ne 2){throw 'TRUST_CONTEXT_CONTENTS'}
    $trustTag='pvh-tls-fixture-trust:'+$plan.Run
    Guard 'TRUST_BUILD'
    $builder=D @('buildx','inspect','desktop-linux');if($builder -notmatch '(?m)^Driver:\s+docker\s*$' -or $builder -notmatch '(?m)^Endpoint:\s+desktop-linux\s*$'){throw 'BUILDER_IDENTITY'}
    $existing=Dock @('image','inspect','--format','{{.Id}}',$trustTag);if($existing.Code -eq 0 -or ($existing.Output+$existing.Error) -notmatch '(?i)no such image|no such object'){throw 'TRUST_TAG_EXISTS'}
    $r=Dock @('buildx','build','--builder','desktop-linux','--load','--platform=linux/amd64','--provenance=false','--sbom=false','--network=none','--pull=false','--no-cache','--build-arg',"PVH_TLS_BASE_IMAGE=$BaseApiImageTag",'--build-arg','PVH_TLS_ORIGINAL_USER=0','--label',$ownerLabel,'-t',$trustTag,$trustRoot) '' 180
    if($r.Code -ne 0){throw 'API_TRUST_BUILD'}
    $trustImage=D @('image','inspect','--format','{{.Id}}|{{.Os}}|{{.Architecture}}|{{if index .Config "User"}}{{index .Config "User"}}{{end}}|{{index .Config.Labels "pvh.sql.fixture"}}',$trustTag)
    if($trustImage -cnotmatch '^sha256:[a-f0-9]{64}\|linux\|amd64\|0\|[a-f0-9]{32}$' -or !$trustImage.EndsWith("|$($plan.Run)")){throw 'API_TRUST_IMAGE'}
    $trustId=$trustImage.Split('|')[0]
    function Assert-ApiContainer([string]$Id,[string]$Name,[string]$Image,[bool]$Attached){
      if(!(IdOK $Id)){throw 'API_CONTAINER_ID'}
      Assert-Network;Assert-Volume;Assert-Container $sqlId $plan.Server $true $true;Assert-Container $clientId $plan.Client $false $true
      $actual=D @('container','inspect','--format','{{.Id}}|{{.Name}}|{{.Image}}|{{index .Config.Labels "pvh.sql.fixture"}}|{{if index .HostConfig "Privileged"}}true{{else}}false{{end}}|{{if index .HostConfig "PublishAllPorts"}}true{{else}}false{{end}}|{{if index .HostConfig "Binds"}}{{len (index .HostConfig "Binds")}}{{else}}0{{end}}|{{if index .HostConfig "PortBindings"}}{{len (index .HostConfig "PortBindings")}}{{else}}0{{end}}|{{if .Mounts}}{{len .Mounts}}{{else}}0{{end}}|{{.HostConfig.Memory}}|{{.HostConfig.NanoCpus}}',$Id)
      if($actual -cne "$Id|/$Name|$Image|$($plan.Run)|false|false|0|0|0|805306368|500000000"){throw 'API_CONTAINER_OWNERSHIP'}
      $net=D @('container','inspect','--format','{{len .NetworkSettings.Networks}}|{{range $k,$v := .NetworkSettings.Networks}}{{$k}}|{{$v.NetworkID}}{{end}}',$Id)
      if($net -cne "1|$($plan.Network)|$networkId" -and ($Attached -or $net -cne "1|$($plan.Network)|")){throw 'API_CONTAINER_NETWORK'}
      $mode=D @('container','inspect','--format','{{.HostConfig.NetworkMode}}|{{.Config.Hostname}}|{{range .HostConfig.Dns}}{{.}};{{end}}',$Id)
      if($mode -cnotin @("$networkId|$Name|127.0.0.1;","$($plan.Network)|$Name|127.0.0.1;")){throw 'API_NETWORK_MODE'}
      $members=@((D @('network','inspect','--format','{{range $k,$v := .Containers}}{{$k}}{{println}}{{end}}',$networkId)) -split '\r?\n'|Where-Object {$_})
      if($Attached -and ($members.Count -ne 3 -or $Id -cnotin $members -or $sqlId -cnotin $members -or $clientId -cnotin $members)){throw 'API_NETWORK_MEMBERSHIP'}
      if(!$Attached -and ($members.Count -notin @(2,3) -or $sqlId -cnotin $members -or $clientId -cnotin $members -or ($members.Count -eq 3 -and $Id -cnotin $members))){throw 'API_NETWORK_MEMBERSHIP'}
    }
    $stage='EF_MIGRATOR_LOGIN_CREATE'
    Assert-Effects
    $migrationLogin='pvh_tls_migrator_'+$plan.Run
    $migrationPassword='Pvh!9a'+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    Require-Sql 'master' "SET NOCOUNT ON; IF DB_NAME()<>N'master' OR DB_ID(N'$($plan.Source)') IS NULL OR EXISTS(SELECT 1 FROM sys.server_principals WHERE name=N'$migrationLogin') THROW 51000,'Migrator identity guard',1; CREATE LOGIN [$migrationLogin] WITH PASSWORD=N'$migrationPassword', CHECK_POLICY=ON, DEFAULT_DATABASE=[$($plan.Source)]; GRANT VIEW SERVER PERFORMANCE STATE TO [$migrationLogin]; SELECT 'MIGRATOR_LOGIN_CREATED';" 'MIGRATOR_LOGIN_CREATED'
    $stage='EF_MIGRATOR_USER_CREATE'
    Require-Sql $plan.Source "SET NOCOUNT ON; IF DB_NAME()<>N'$($plan.Source)' OR EXISTS(SELECT 1 FROM sys.tables WHERE is_ms_shipped=0) THROW 51000,'Migrator fixture guard',1; CREATE USER [$migrationLogin] FOR LOGIN [$migrationLogin]; ALTER ROLE db_ddladmin ADD MEMBER [$migrationLogin]; ALTER ROLE db_datareader ADD MEMBER [$migrationLogin]; ALTER ROLE db_datawriter ADD MEMBER [$migrationLogin]; SELECT 'MIGRATOR_USER_CREATED';" 'MIGRATOR_USER_CREATED'
    $stage='EF_HELPER_ACQUIRE'
    Guard 'EF_HELPER_ACQUIRE';Assert-Effects
    $membersFormat='{{range $k,$v := .Containers}}{{$k}}|{{$v.EndpointID}}|{{$v.IPv4Address}}{{println}}{{end}}'
    $membersBefore=D @('network','inspect','--format',$membersFormat,$networkId)
    $gateway=D @('network','inspect','--format','{{range .IPAM.Config}}{{.Gateway}}{{println}}{{end}}',$networkId)
    $apiName='pvh-ef-helper-'+$plan.Run;$apiImage=$trustId
    $acquisitionAmbiguous=$true
    $apiId=D @('create','--pull','never','--label',$ownerLabel,'--name',$apiName,'--hostname',$apiName,'--network',$networkId,'--network-alias',$apiName,'--dns','127.0.0.1','--memory','768m','--cpus','0.5','--entrypoint','/bin/sh',$apiImage,'-c','exec sleep infinity')
    $acquisitionAmbiguous=$false
    try{
      Assert-ApiContainer $apiId $apiName $apiImage $false
      $entry=D @('container','inspect','--format','{{json .Config.Entrypoint}}|{{json .Config.Cmd}}',$apiId)
      if($entry -cne '["/bin/sh"]|["-c","exec sleep infinity"]'){throw 'HELPER_ENTRYPOINT'}
      $null=D @('start',$apiId)
      function Read-HelperEndpoint {
        Assert-ApiContainer $apiId $apiName $apiImage $true
        $membersAfter=D @('network','inspect','--format',$membersFormat,$networkId)
        $bound=Get-PvhEfFixtureHelperEndpoint $membersBefore $membersAfter $sqlId $clientId $apiId $endpointBinding.SqlIp $endpointBinding.ClientIp $endpointBinding.Prefix $gateway
        $record=D @('container','inspect','--format','{{range $k,$v := .NetworkSettings.Networks}}{{$v.EndpointID}}|{{$v.IPAddress}}|{{$v.IPPrefixLen}}|{{json $v.Gateway}}{{end}}',$apiId)
        if($record -cne "$($bound.EndpointId)|$($bound.Ip)|$($bound.Prefix)|`"`""){throw 'HELPER_CONTAINER_ENDPOINT'}
        return $bound
      }
      $helperEndpoint=Read-HelperEndpoint
      $stage='EF_HELPER_COPY'
      Guard 'EF_HELPER_COPY'
      $null=D @('exec',$apiId,'/bin/sh','-c','set -eu; test ! -e /fixture; test ! -L /fixture')
      $null=D @('cp',$helperPublish,"${apiId}:/fixture") '' 120
      $checked=Read-HelperEndpoint
      if($checked.Ip -cne $helperEndpoint.Ip -or $checked.EndpointId -cne $helperEndpoint.EndpointId){throw 'HELPER_ENDPOINT_CHANGED'}
      $manifestSh='set -eu; cd /fixture; test -z "$(find . -type l -print -quit)"; find . -type f -exec sh -c ''for f do h=$(sha256sum "$f"); h=${h%% *}; printf "%s|%s|%s\n" "${f#./}" "$(stat -c %s "$f")" "$h"; done'' sh {} +'
      $remoteManifest=D @('exec',$apiId,'/bin/sh','-c',$manifestSh) '' 90
      $remoteRecords=@()
      foreach($line in @($remoteManifest -split '\r?\n'|Where-Object{$_})){
        if($line -cnotmatch '^([A-Za-z0-9_.+/-]+)\|([0-9]+)\|([a-f0-9]{64})$'){throw 'HELPER_REMOTE_MANIFEST'}
        $remoteRecords+=($Matches[1]+'|'+$Matches[2]+'|'+$Matches[3].ToUpperInvariant())
      }
      [Array]::Sort($remoteRecords,[StringComparer]::Ordinal)
      $remoteHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($remoteRecords -join "`n")))
      if($remoteRecords.Count -ne 69 -or $remoteHash -cne $helperManifestHash){throw 'HELPER_REMOTE_MANIFEST'}
      $inputPath=PathOf 'pvh-api-migrator-input.json'
      $input=[ordered]@{run=$plan.Run;sourceId=$plan.SourceId;sqlIp=$endpointBinding.SqlIp;clientIp=$helperEndpoint.Ip;password=$migrationPassword}
      [IO.File]::WriteAllText($inputPath,($input|ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false));$input=$null;$migrationPassword=$null
      Assert-PrivateFile $inputPath;$null=D @('cp',$inputPath,"${apiId}:/fixture/input.json")
      Remove-Item -LiteralPath $inputPath -Force
      $null=D @('exec',$apiId,'/bin/sh','-c','set -eu; test -f /fixture/input.json; test ! -L /fixture/input.json; chmod 600 /fixture/input.json')
      $stage='EF_HELPER_RUN'
      Guard 'EF_HELPER_RUN'
      $checked=Read-HelperEndpoint
      if($checked.Ip -cne $helperEndpoint.Ip -or $checked.EndpointId -cne $helperEndpoint.EndpointId){throw 'HELPER_ENDPOINT_CHANGED'}
      $r=Dock @('exec',$apiId,'dotnet','/fixture/PvhApiTlsMigrationFixture.dll','--run-synthetic') '' 780
      $efRuntimeReceipt=Get-PvhEfFixtureReceipt $r.Code ($r.Output+[Environment]::NewLine+$r.Error)
      $schemaSessionVerified=$efRuntimeReceipt.IdentityVerified;$schemaProgress=$efRuntimeReceipt.Progress
      if(!$efRuntimeReceipt.Valid){throw 'HELPER_RECEIPT_INVALID'}
      if(!$efRuntimeReceipt.Success -or $r.Code -ne 0){throw 'HELPER_RUNTIME_BLOCKED'}
      $checked=Read-HelperEndpoint
      if($checked.Ip -cne $helperEndpoint.Ip -or $checked.EndpointId -cne $helperEndpoint.EndpointId){throw 'HELPER_ENDPOINT_CHANGED'}
      $schemaApplied=$true
    }finally{
      if($apiId){Assert-ApiContainer $apiId $apiName $apiImage $false;$null=D @('rm','-f',$apiId);Assert-Removed 'container' $apiId;$apiId=$null}
    }
    $stage='EF_MIGRATOR_ROLLBACK'
    Assert-Effects
    Require-Sql $plan.Source "SET NOCOUNT ON; IF DB_NAME()<>N'$($plan.Source)' THROW 51000,'Migrator identity',1; DROP USER [$migrationLogin]; IF EXISTS(SELECT 1 FROM sys.database_principals WHERE name=N'$migrationLogin') THROW 51000,'Migrator user cleanup',1; SELECT 'MIGRATOR_USER_REMOVED';" 'MIGRATOR_USER_REMOVED'
    Require-Sql 'master' "SET NOCOUNT ON; IF DB_NAME()<>N'master' THROW 51000,'Migrator identity',1; REVOKE VIEW SERVER PERFORMANCE STATE FROM [$migrationLogin]; DROP LOGIN [$migrationLogin]; IF EXISTS(SELECT 1 FROM sys.server_principals WHERE name=N'$migrationLogin') THROW 51000,'Migrator login cleanup',1; SELECT 'MIGRATOR_LOGIN_REMOVED';" 'MIGRATOR_LOGIN_REMOVED'
    Assert-Effects
    function Require-ApiSql([string]$Database,[string]$Batch,[string]$Marker,[string]$Phase){
      Assert-Effects
      $r=Sql $plan.Endpoint $Database $Batch $false 60
      $script:apiSqlDiagnostic=Get-PvhApiFixtureSqlDiagnostic $r.Code ($r.Output+[Environment]::NewLine+$r.Error) $Phase $Marker
      if($r.Code -ne 0 -or $r.Output.Trim() -cne $Marker -or $script:apiSqlDiagnostic.Category -cne 'ACCEPTED'){throw 'API_SQL_MARKER'}
    }
    $stage='API_SCHEMA_LOGIN_CREATE'
    $apiPassword='Pvh!9a'+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $apiLogin='pvh_tls_api_'+$plan.Run
    $apiApp='PVH_TLS_FIXTURE_'+$plan.Run
    Require-ApiSql 'master' "SET NOCOUNT ON; IF DB_NAME()<>N'master' OR DB_ID(N'$($plan.Source)') IS NULL OR EXISTS(SELECT 1 FROM sys.server_principals WHERE name=N'$apiLogin') THROW 51000,'API identity guard',1; CREATE LOGIN [$apiLogin] WITH PASSWORD=N'$apiPassword', CHECK_POLICY=ON, DEFAULT_DATABASE=[$($plan.Source)]; SELECT 'API_LOGIN_CREATED';" 'API_LOGIN_CREATED' 'LOGIN_CREATE'
    $stage='API_SCHEMA_USER_CREATE'
    Require-ApiSql $plan.Source "SET NOCOUNT ON; IF DB_NAME()<>N'$($plan.Source)' THROW 51000,'API db guard',1; CREATE USER [$apiLogin] FOR LOGIN [$apiLogin]; ALTER ROLE db_datareader ADD MEMBER [$apiLogin]; EXECUTE AS USER=N'$apiLogin'; IF ISNULL(HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory',N'OBJECT',N'SELECT'),-1)<>1 OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory',N'OBJECT',N'INSERT'),-1)<>0 OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory',N'OBJECT',N'UPDATE'),-1)<>0 OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory',N'OBJECT',N'DELETE'),-1)<>0 OR ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),N'DATABASE',N'CREATE TABLE'),-1)<>0 BEGIN REVERT; THROW 51000,'API permission fence',1; END; REVERT; SELECT 'API_USER_CREATED';" 'API_USER_CREATED' 'USER_CREATE'
    $stage='API_SCHEMA_FINGERPRINT_INITIAL'
    function Read-ApiFingerprint {
      Assert-Effects
      $batch=@"
SET NOCOUNT ON;
IF DB_NAME()<>N'$($plan.Source)' THROW 51000,'Fixture DB',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas') OR EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261226233733_AsaasProductionPersistenciaSegregada') THROW 51000,'Fixture ledger range',1;
DECLARE @a nvarchar(max)=(SELECT s.name AS [schema],t.name AS [table],c.column_id,c.name,c.user_type_id,c.max_length,c.precision,c.scale,c.is_nullable,c.is_identity,c.is_computed FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id JOIN sys.columns c ON c.object_id=t.object_id ORDER BY s.name,t.name,c.column_id FOR JSON PATH);
DECLARE @b nvarchar(max)=(SELECT OBJECT_SCHEMA_NAME(i.object_id) AS [schema],OBJECT_NAME(i.object_id) AS [table],i.index_id,i.name,i.type,i.is_unique,i.is_primary_key,i.filter_definition,c.index_column_id,c.column_id,c.key_ordinal,c.is_descending_key,c.is_included_column FROM sys.indexes i JOIN sys.index_columns c ON i.object_id=c.object_id AND i.index_id=c.index_id WHERE OBJECTPROPERTY(i.object_id,'IsUserTable')=1 ORDER BY OBJECT_SCHEMA_NAME(i.object_id),OBJECT_NAME(i.object_id),i.index_id,c.index_column_id FOR JSON PATH,INCLUDE_NULL_VALUES);
DECLARE @c nvarchar(max)=(SELECT OBJECT_NAME(parent_object_id) AS [table],name,definition FROM sys.check_constraints ORDER BY OBJECT_NAME(parent_object_id),name FOR JSON PATH,INCLUDE_NULL_VALUES);
DECLARE @d nvarchar(max)=(SELECT OBJECT_NAME(parent_object_id) AS [table],name,definition,parent_column_id FROM sys.default_constraints ORDER BY OBJECT_NAME(parent_object_id),name FOR JSON PATH);
DECLARE @e nvarchar(max)=(SELECT OBJECT_NAME(f.parent_object_id) AS [table],f.name,OBJECT_NAME(f.referenced_object_id) AS referenced_table,c.constraint_column_id,c.parent_column_id,c.referenced_column_id,f.delete_referential_action,f.update_referential_action FROM sys.foreign_keys f JOIN sys.foreign_key_columns c ON c.constraint_object_id=f.object_id ORDER BY OBJECT_NAME(f.parent_object_id),f.name,c.constraint_column_id FOR JSON PATH);
DECLARE @h nvarchar(max)=(SELECT MigrationId,ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId FOR JSON PATH);
IF @a IS NULL OR @h IS NULL OR (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory)<>60 THROW 51000,'Fixture incomplete',1;
SELECT CONCAT(CONVERT(varchar(64),HASHBYTES('SHA2_256',CONCAT(@a,N'|',@b,N'|',@c,N'|',@d,N'|',@e)),2),'|',CONVERT(varchar(64),HASHBYTES('SHA2_256',@h),2),'|',(SELECT COUNT(*) FROM dbo.__EFMigrationsHistory),'|',(SELECT COUNT(*) FROM sys.tables));
"@
      $r=Sql $plan.Endpoint $plan.Source $batch $false 20
      $script:apiSqlDiagnostic=Get-PvhApiFixtureSqlDiagnostic $r.Code ($r.Output+[Environment]::NewLine+$r.Error) 'FINGERPRINT'
      if($r.Code -ne 0 -or $script:apiSqlDiagnostic.Category -cne 'ACCEPTED' -or $r.Output -cnotmatch '^[A-F0-9]{64}\|[A-F0-9]{64}\|[1-9][0-9]{1,3}\|[1-9][0-9]{0,3}$'){throw 'API_FINGERPRINT'}
      return $r.Output
    }
    $schemaBefore=Read-ApiFingerprint
    function HttpStatus([string]$Name,[string]$Path){
      if($Name -cne $apiName -or $Path -cnotin @('/health','/api/portal/planos-empresas')){throw 'API_HTTP_TARGET'}
      # Probe only via internal client. Bash's /dev/tcp; no host port or external client.
      $sh='set -eu; exec 3<>/dev/tcp/"$1"/8080; printf "GET %s HTTP/1.1\r\nHost: %s\r\nConnection: close\r\n\r\n" "$2" "$1" >&3; IFS= read -r line <&3; printf "%s" "$line"'
      $r=Dock @('exec',$clientId,'/bin/bash','-c',$sh,'sh',$Name,$Path) '' 30
      if($r.Code -ne 0){return 0}
      if($r.Output -cmatch '^HTTP/1\.[01] ([1-5][0-9][0-9])(?: |$)'){return [int]$Matches[1]}
      return 0
    }
    foreach($variant in @('UNTRUSTED_CA','WRONG_SAN','TRUSTED')){
      $stage='API_'+$variant;Guard 'API_VARIANT';Assert-Effects
      $apiName='pvh-api-'+$plan.Run+'-'+$variant.ToLowerInvariant().Replace('_','-')
      $image=if($variant -eq 'UNTRUSTED_CA'){$BaseApiImageId}else{$trustId}
      $server=if($variant -eq 'WRONG_SAN'){$plan.WrongEndpoint}else{$plan.Endpoint}
      $apiConnection="Server=tcp:$server,1433;Database=$($plan.Source);User ID=$apiLogin;Password=$apiPassword;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5;Application Name=$apiApp"
      $configPath=PathOf 'api-config.json'
      $config=[ordered]@{ConnectionStrings=@{DefaultConnection=$apiConnection};Asaas=@{Environment='Production';Enabled=$false;AllowAutomaticMigrations=$false;Production=@{RuntimeEnabled=$false;ReadOnlyProbeEnabled=$false};SandboxWritesEnabled=$false;SandboxCheckoutEnabled=$false;SandboxPublicCheckoutEnabled=$false;SandboxMensalidadeCheckoutEnabled=$false;SandboxSegundaViaBeneficiarioEnabled=$false;SandboxWebhooksEnabled=$false;SandboxFinancialPostingEnabled=$false;SandboxWorkerEnabled=$false;SandboxReadProbeEnabled=$false};Database=@{AutoMigrateOnStartup=$false};Email=@{Enabled=$false};Jwt=@{SecretKey=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32));Issuer='fixture';Audience='fixture'};Logging=@{LogLevel=@{Default='Information';'Microsoft.EntityFrameworkCore.Database.Command'='Warning'}}}
      [IO.File]::WriteAllText($configPath,($config|ConvertTo-Json -Depth 8 -Compress))
      $config=$null;$apiConnection=$null
      Assert-PrivateFile $configPath
      $acquisitionAmbiguous=$true
      $apiId=D @('create','--pull','never','--label',$ownerLabel,'--name',$apiName,'--hostname',$apiName,'--network',$networkId,'--network-alias',$apiName,'--dns','127.0.0.1','--memory','768m','--cpus','0.5','-e','ASPNETCORE_ENVIRONMENT=Production','-e','DOTNET_ENVIRONMENT=Production',$image)
      $apiImage=$image;$acquisitionAmbiguous=$false
      try{
        Assert-ApiContainer $apiId $apiName $apiImage $false
        $null=D @('cp',$configPath,"${apiId}:/app/appsettings.json")
        $null=D @('start',$apiId)
        Assert-ApiContainer $apiId $apiName $apiImage $true
        Remove-Item -LiteralPath $configPath -Force
        $health=0
        for($i=0;$i -lt 20;$i++){ $health=HttpStatus $apiName '/health';if($health -eq 200){break};Start-Sleep -Seconds 2}
        if($health -ne 200){throw 'API_HEALTH_FAILED'}
        $http=HttpStatus $apiName '/api/portal/planos-empresas'
        if($variant -eq 'TRUSTED'){
          if($http -ne 200){throw 'API_DB_HTTP_FAILED'}
          Assert-ApiContainer $apiId $apiName $apiImage $true
          $ip=D @('container','inspect','--format','{{range $k,$v := .NetworkSettings.Networks}}{{$v.IPAddress}}{{end}}',$apiId)
          if($ip -cnotmatch '^\d{1,3}(?:\.\d{1,3}){3}$'){throw 'API_CLIENT_IP'}
          $proof=Sql $plan.Endpoint 'master' "SET NOCOUNT ON; IF NOT EXISTS(SELECT 1 FROM sys.dm_exec_sessions s JOIN sys.dm_exec_connections c ON c.session_id=s.session_id WHERE s.login_name=N'$apiLogin' AND s.program_name=N'$apiApp' AND c.client_net_address=N'$ip' AND c.encrypt_option=N'TRUE') THROW 51000,'API TLS proof',1; IF EXISTS(SELECT 1 FROM sys.dm_exec_sessions s JOIN sys.dm_exec_connections c ON c.session_id=s.session_id WHERE s.login_name=N'$apiLogin' AND (s.program_name<>N'$apiApp' OR c.client_net_address<>N'$ip' OR c.encrypt_option<>N'TRUE')) THROW 51000,'API TLS conflict',1; SELECT 'API_SQL_TLS_OK';" $false 5
          if($proof.Code -ne 0 -or $proof.Output -cne 'API_SQL_TLS_OK'){throw 'API_SQL_TLS_FAILED'}
          $apiPositive=$true
        }else{
          if($http -ne 500){throw 'API_TLS_NEGATIVE_HTTP'}
          $log=Dock @('logs','--tail','70',$apiId) '' 15
          $san=$log.Output+$log.Error
          if($log.Code -ne 0){throw 'API_TLS_NEGATIVE_LOG'}
          if($variant -eq 'UNTRUSTED_CA'){
            if($san -notmatch '(?i)RemoteCertificateChainErrors|certificate chain was issued by an authority that is not trusted|certificate verify failed|unable to get local issuer certificate'){throw 'API_CA_NOT_REJECTED'}
            $apiCaNegative=$true
          }else{
            if($san -notmatch '(?i)RemoteCertificateNameMismatch|hostname mismatch|target principal name is incorrect|certificate name mismatch'){throw 'API_SAN_NOT_REJECTED'}
            $apiSanNegative=$true
          }
          $san=$null;$log=$null
        }
        Write-Output "$variant HEALTH=$health DB_HTTP=$http"
      }finally{
        if($apiId){Assert-ApiContainer $apiId $apiName $apiImage $false;$null=D @('rm','-f',$apiId);Assert-Removed 'container' $apiId;$apiId=$null}
      }
      Assert-Effects
      if((Read-ApiFingerprint) -cne $schemaBefore){throw 'API_SCHEMA_CHANGED'}
    }
    $apiPassword=$null
    $schemaAfter=Read-ApiFingerprint
    if($schemaAfter -cne $schemaBefore -or !$apiPositive -or !$apiCaNegative -or !$apiSanNegative){throw 'API_RESULT'}
    $stage='API_ROLLBACK'; Assert-Effects
    Require-ApiSql $plan.Source "SET NOCOUNT ON; IF DB_NAME()<>N'$($plan.Source)' THROW 51000,'Fixture identity',1; DROP USER [$apiLogin]; SELECT 'API_USER_REMOVED';" 'API_USER_REMOVED' 'ROLLBACK_USER'
    Require-ApiSql 'master' "SET NOCOUNT ON; IF DB_NAME()<>N'master' THROW 51000,'Fixture identity',1; DROP LOGIN [$apiLogin]; SELECT 'API_LOGIN_REMOVED';" 'API_LOGIN_REMOVED' 'ROLLBACK_LOGIN'
    if((Read-ApiFingerprint) -cne $schemaBefore){throw 'API_ROLLBACK_CHANGED'}
    $succeeded=$true
}catch {
  # Report phase only. No raw errors, credentials, paths, SQL, or logs.
  $specific=$_.Exception.Message
  $fixed=@('SCHEMA_REPARSE','SCHEMA_PIN','HELPER_PUBLISH_PATH','HELPER_PUBLISH_REPARSE','HELPER_PUBLISH_CONTENT','HELPER_MANIFEST_PIN','HELPER_ASSEMBLY_PIN','HELPER_ENTRYPOINT','HELPER_CONTAINER_ENDPOINT','HELPER_ENDPOINT_CHANGED','HELPER_REMOTE_MANIFEST','HELPER_RECEIPT_INVALID','HELPER_RUNTIME_BLOCKED','HELPER_IPV4','HELPER_MEMBERSHIP','HELPER_MEMBER_ID','HELPER_SUBNET','HELPER_MEMBER_RECORD','HELPER_MEMBER_CHANGED','SCHEMA_ORCHESTRATION_PIN','DERIVED_SCHEMA_PIN','API_MIGRATION_PROGRESS','ORIGINAL_SCHEMA_PIN','SCHEMA_LINE_ENDINGS','ORIGINAL_BATCH_COUNT','ORIGINAL_TRAILING_SQL','ORIGINAL_MIGRATION_SHAPE','ORIGINAL_MIGRATION_IDS','KNOWN_INDEX_CHANGED','KNOWN_BOUNDARY_CHANGED','ORIGINAL_MIGRATION_COUNT','INSERTION_SCOPE','DERIVED_BATCH_COUNT','REVERSE_INSERTION_MISMATCH','ORIGINAL_RECONSTRUCTION_MISMATCH','API_SCHEMA_APPLY','API_SQL_MARKER','API_FINGERPRINT','API_IMAGE_PIN','API_IMAGE_IDENTITY','API_TRUST_CONTEXT_EXISTS','TRUST_TEMPLATE_PIN','TRUST_CONTEXT_CONTENTS','BUILDER_IDENTITY','TRUST_TAG_EXISTS','API_TRUST_BUILD','API_TRUST_IMAGE','API_CONTAINER_ID','API_CONTAINER_OWNERSHIP','API_CONTAINER_NETWORK','API_NETWORK_MODE','API_NETWORK_MEMBERSHIP','API_HTTP_TARGET','API_HEALTH_FAILED','API_DB_HTTP_FAILED','API_CLIENT_IP','API_SQL_TLS_FAILED','API_TLS_NEGATIVE_HTTP','API_TLS_NEGATIVE_LOG','API_CA_NOT_REJECTED','API_SAN_NOT_REJECTED','API_SCHEMA_CHANGED','API_RESULT','API_ROLLBACK_CHANGED','CPU_HIGH','RAM_LOW','DISK_LOW','ACTION_PRESENT','IDLE_CHANGED','IDLE_SET_CHANGED','IDLE_BUSY','CONTEXT','NETWORK_OWNERSHIP','VOLUME_OWNERSHIP','CONTAINER_OWNERSHIP','ENDPOINT_BINDING_CHANGED')
  if($specific -cin $fixed){$candidateFault=$specific}
  elseif($specific -ceq 'Docker operation failed'){$candidateFault='DOCKER_OPERATION_FAILED'}
  elseif($specific -ceq 'Native bounded time exceeded'){$candidateFault='NATIVE_TIMEOUT'}
  elseif($specific -ceq 'Native output exceeds bound'){$candidateFault='NATIVE_OUTPUT_LIMIT'}
  Write-Output "BLOCKED: $stage / $candidateFault"
}finally{
  if($apiId){
    try{Assert-ApiContainer $apiId $apiName $apiImage $false;$null=D @('rm','-f',$apiId);Assert-Removed 'container' $apiId;$apiId=$null}catch{$clean=$false;$acquisitionAmbiguous=$true}
  }
  if($trustId -and $trustTag){
    try{
      $actual=D @('image','inspect','--format','{{.Id}}|{{index .Config.Labels "pvh.sql.fixture"}}',$trustTag)
      if($actual -cne "$trustId|$($plan.Run)"){throw 'TRUST_IMAGE_OWNERSHIP'}
      $null=D @('image','rm',$trustTag)
      $gone=Dock @('image','inspect','--format','{{.Id}}',$trustTag)
      if($gone.Code -eq 0 -or ($gone.Output+$gone.Error) -notmatch '(?i)no such image|no such object'){throw 'TRUST_TAG_CLEANUP'}
    }catch{$clean=$false}
  }
  if($trustTag -and !$trustId){try{$unknown=Dock @('image','inspect','--format','{{.Id}}',$trustTag);if($unknown.Code -eq 0 -or ($unknown.Output+$unknown.Error) -notmatch '(?i)no such image|no such object'){$clean=$false}}catch{$clean=$false}}
  if($trustCreated){
    try{
      $t=Get-Item -LiteralPath $trustRoot -Force
      if($t.FullName -cne $trustRoot -or $t.Name -cne ('trust-'+$plan.Run) -or ($t.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'TRUST_DIR_OWNERSHIP'}
      foreach($f in @(Get-ChildItem -LiteralPath $trustRoot -Force)){
        if($f.Name -cnotin @('Dockerfile','pvh-sql-ca.crt') -or $f.PSIsContainer -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'TRUST_DIR_CONTENT'}
        Remove-Item -LiteralPath $f.FullName -Force
      }
      Remove-Item -LiteralPath $trustRoot -Force
      if(Test-Path -LiteralPath $trustRoot){throw 'TRUST_DIR_CLEANUP'}
    }catch{$clean=$false}
  }
    # Cleanup by known full IDs. No host resource or existing container stop.
    if($acquisitionAmbiguous){$clean=$false}
    $containersGone=-not $acquisitionAmbiguous
    foreach($item in @(@($clientId,$plan.Client,$false),@($sqlId,$plan.Server,$true))){
        if(!$item[0]){continue}
        try{Assert-Network;Assert-Container $item[0] $item[1] $item[2];$null=D @('rm','-f',$item[0]);Assert-Removed 'container' $item[0]}
        catch{$clean=$false;$containersGone=$false}
    }
    if($volumeCreated -and $containersGone){
        try{Assert-Volume;$consumers=D @('ps','-a','--filter',"volume=$($plan.Volume)",'--no-trunc','--format','{{.ID}}');if($consumers){throw 'VOLUME_IN_USE'};$null=D @('volume','rm',$plan.Volume);Assert-Removed 'volume' $plan.Volume}
        catch{$clean=$false}
    }
    if($networkId -and $containersGone){
        try{Assert-Network;$members=D @('network','inspect','--format','{{len .Containers}}',$networkId);if($members -cne '0'){throw 'NETWORK_IN_USE'};$null=D @('network','rm',$networkId);Assert-Removed 'network' $networkId}
        catch{$clean=$false}
    }
    if($privateCreated){
        try{
            Assert-PrivateDir
            foreach($entry in @(Get-ChildItem -LiteralPath $privateDir -Force)){
                if($entry.Name -cnotin $privateNames -or $entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'PRIVATE_CLEANUP_SCOPE'}
                Assert-PrivateFile $entry.FullName;Remove-Item -LiteralPath $entry.FullName -Force
            }
            Remove-Item -LiteralPath $privateDir -Force; if(Test-Path -LiteralPath $privateDir){throw 'PRIVATE_CLEANUP_UNCONFIRMED'}
        }catch{$clean=$false}
    }
}
$result=[pscustomobject]@{State=if($succeeded -and $clean){'SYNTHETIC_API_TLS_PASSED'}else{'SYNTHETIC_API_TLS_BLOCKED'};Run=$plan.Run;Stage=$stage;FailureCode=$candidateFault;SqlDiagnostic=$apiSqlDiagnostic;SchemaSessionVerified=$schemaSessionVerified;SchemaApplied=$schemaApplied;MigrationProgress=$schemaProgress;OriginalSchemaSha256=$ExpectedSchemaSha256;HelperManifestSha256=$helperManifestHash;EfRuntimeReceipt=$efRuntimeReceipt;SqlImage=$SqlImageId;BaseApiImage=$BaseApiImageId;TrustedApiImage=$trustId;TlsLoginVerified=$tlsLoginVerified;InstanceIdentityVerified=$instanceIdentityVerified;EndpointBindingVerified=$endpointBindingVerified;CaSha256=if($tlsLoginVerified){$caHash}else{$null};UnknownCaRejected=$apiCaNegative;WrongSanRejected=$apiSanNegative;TrustedApiSqlVerified=$apiPositive;SchemaBefore=$schemaBefore;SchemaAfter=$schemaAfter;CleanupConfirmed=$clean;OperationalHomologation=$false;CanOperate=$false}
$result|ConvertTo-Json -Depth 4 -Compress
if($succeeded -and $clean){exit 0};exit 2
