#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Deny')]
param(
    [Parameter(ParameterSetName='SelfTest',Mandatory)][switch]$SelfTest,
    [Parameter(ParameterSetName='Fixture',Mandatory)][switch]$RunSynthetic,
    [Parameter(ParameterSetName='Fixture',Mandatory)][string]$SqlImageId,
    [Parameter(ParameterSetName='Fixture',Mandatory)][switch]$AcceptSqlDeveloperFixtureLicense
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if($SelfTest){ & (Join-Path $PSScriptRoot 'Test-PvhSqlBackupRestoreFixture.Guards.ps1'); exit 0 }
if(!$RunSynthetic -or !$AcceptSqlDeveloperFixtureLicense){Write-Output 'BLOCKED: EXPLICIT_SYNTHETIC_ONLY';exit 2}
Import-Module (Join-Path $PSScriptRoot 'PvhSqlBackupRestoreFixture.Guards.psm1') -Force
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
$privateNames=@('ca.crt','ca.key','ca.srl','server.crt','server.key','server.csr','extensions.txt','mssql.conf','fixture.secret')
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
    $seed=@"
SET NOCOUNT ON;
IF DB_NAME()<>N'$($plan.Source)' THROW 51000,'Fixture source mismatch',1;
CREATE TABLE dbo.PvhFixture (RunId char(32) NOT NULL PRIMARY KEY, SourceId char(32) NOT NULL, Sentinel int NOT NULL);
INSERT dbo.PvhFixture VALUES(N'$($plan.Run)',N'$($plan.SourceId)',42);
CREATE TABLE dbo.__EFMigrationsHistory(MigrationId nvarchar(150) NOT NULL PRIMARY KEY,ProductVersion nvarchar(32) NOT NULL);
INSERT dbo.__EFMigrationsHistory VALUES(N'20261226000000_Fixture',N'10.0.0');
SELECT 'SOURCE_SEEDED';
"@
    Require-Sql $plan.Source $seed 'SOURCE_SEEDED'
    $schema=Read-SourceFingerprint $plan.Source $plan.SourceData $plan.SourceLog;Receipt 'SOURCE_ID' '' 0 $schema
    $stage='NEW_BACKUP_CHECKSUM';Assert-Effects
    $null=D @('exec',$sqlId,'/bin/sh','-c','set -eu; test ! -e "$1"; test ! -L "$1"; test "$(stat -c %a "$(dirname "$1")")" = 700','sh',$plan.Backup)
    $batch=@"
SET NOCOUNT ON;
IF DB_NAME()<>N'$($plan.Source)' THROW 51000,'Fixture source mismatch',1;
BACKUP DATABASE [$($plan.Source)] TO DISK=N'$($plan.Backup)' WITH COPY_ONLY, CHECKSUM;
IF (SELECT COUNT(*) FROM msdb.dbo.backupset b JOIN msdb.dbo.backupmediafamily f ON b.media_set_id=f.media_set_id WHERE b.database_name=N'$($plan.Source)' AND b.type='D' AND b.is_copy_only=1 AND b.has_backup_checksums=1 AND f.physical_device_name=N'$($plan.Backup)')<>1 THROW 51000,'Backup metadata mismatch',1;
SELECT 'BACKUP_OK';
"@
    Assert-Effects;$r=Sql $plan.Endpoint $plan.Source $batch $false 120
    if($r.Code -ne 0 -or @($r.Output -split '\r?\n'|Where-Object{$_.Trim() -ceq 'BACKUP_OK'}).Count -ne 1){throw 'BACKUP_FAILED'}
    Assert-Effects;$null=D @('exec',$sqlId,'/bin/sh','-c','set -eu; test -f "$1"; test ! -L "$1"; test "$(stat -c %h "$1")" = 1; chmod 600 "$1"','sh',$plan.Backup)
    $artifact=Artifact;Receipt 'NEW_BACKUP_CHECKSUM' $artifact.Hash $artifact.Bytes
    $stage='VERIFYONLY_CHECKSUM';Assert-Effects
    $r=Sql $plan.Endpoint 'master' "SET NOCOUNT ON; RESTORE HEADERONLY FROM DISK=N'$($plan.Backup)';" $true
    if($r.Code -ne 0){throw 'HEADER_FAILED'};$header=Read-PvhFixtureHeader @($r.Output -split '\r?\n') $plan
    Require-Sql 'master' "SET NOCOUNT ON; IF (SELECT COUNT(*) FROM msdb.dbo.backupset b JOIN msdb.dbo.backupmediafamily f ON b.media_set_id=f.media_set_id WHERE b.database_name=N'$($plan.Source)' AND b.backup_set_uuid=CONVERT(uniqueidentifier,N'$($header.BackupSetGuid)') AND f.physical_device_name=N'$($plan.Backup)')<>1 THROW 51000,'Backup header catalog mismatch',1; SELECT 'HEADER_LINEAGE_OK';" 'HEADER_LINEAGE_OK'
    Assert-Effects;$r=Sql $plan.Endpoint 'master' "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK=N'$($plan.Backup)' WITH FILE=1;" $true
    if($r.Code -ne 0 -or !(Read-PvhFixtureFileList @($r.Output -split '\r?\n') $plan)){throw 'FILELIST_FAILED'}
    Assert-Effects;$r=Sql $plan.Endpoint 'master' "SET NOCOUNT ON; RESTORE VERIFYONLY FROM DISK=N'$($plan.Backup)' WITH FILE=1,CHECKSUM; SELECT 'VERIFY_OK';" $false 120
    if($r.Code -ne 0 -or @($r.Output -split '\r?\n'|Where-Object{$_.Trim() -ceq 'VERIFY_OK'}).Count -ne 1){throw 'VERIFY_FAILED'}
    Match-Artifact $artifact (Artifact);Receipt 'VERIFYONLY_CHECKSUM' $artifact.Hash $artifact.Bytes
    $stage='RESTORE_DISTINCT'
    Assert-Effects;$null=D @('exec',$sqlId,'/bin/sh','-c','set -eu; for f in "$@"; do test ! -e "$f"; test ! -L "$f"; done','sh',$plan.DestinationData,$plan.DestinationLog)
    Match-Artifact $artifact (Artifact)
    $restore=@"
SET NOCOUNT ON;
IF DB_NAME()<>N'master' OR DB_ID(N'$($plan.Destination)') IS NOT NULL OR DB_ID(N'$($plan.Source)') IS NULL THROW 51000,'Fixture restore target mismatch',1;
RESTORE DATABASE [$($plan.Destination)] FROM DISK=N'$($plan.Backup)' WITH FILE=1,CHECKSUM,RECOVERY,MOVE N'pvh_fixture_data' TO N'$($plan.DestinationData)',MOVE N'pvh_fixture_log' TO N'$($plan.DestinationLog)';
IF DB_ID(N'$($plan.Destination)') IS NULL OR DB_ID(N'$($plan.Destination)')=DB_ID(N'$($plan.Source)') THROW 51000,'Restore identity mismatch',1;
SELECT 'RESTORE_OK';
"@
    Assert-Effects;$r=Sql $plan.Endpoint 'master' $restore $false 120
    if($r.Code -ne 0 -or @($r.Output -split '\r?\n'|Where-Object{$_.Trim() -ceq 'RESTORE_OK'}).Count -ne 1){throw 'RESTORE_FAILED'}
    Match-Artifact $artifact (Artifact);Receipt 'RESTORE_DISTINCT' $artifact.Hash $artifact.Bytes
    $stage='INTEGRITY_SCHEMA'
    $restored=Read-SourceFingerprint $plan.Destination $plan.DestinationData $plan.DestinationLog
    if($restored -cne $schema){throw 'RESTORE_SCHEMA_MISMATCH'}
    Require-Sql $plan.Destination "SET NOCOUNT ON; IF DB_NAME()<>N'$($plan.Destination)' THROW 51000,'Identity mismatch',1; DBCC CHECKDB (N'$($plan.Destination)') WITH NO_INFOMSGS, ALL_ERRORMSGS; SELECT 'INTEGRITY_OK';" 'INTEGRITY_OK' 120
    Match-Artifact $artifact (Artifact);Receipt 'INTEGRITY_SCHEMA' $artifact.Hash $artifact.Bytes $restored
    $stage='ROLLBACK_CLEANUP'
    Require-Sql 'master' "SET NOCOUNT ON; IF DB_NAME()<>N'master' OR DB_ID(N'$($plan.Destination)') IS NULL OR DB_ID(N'$($plan.Source)') IS NULL OR DB_ID(N'$($plan.Destination)')=DB_ID(N'$($plan.Source)') THROW 51000,'Cleanup identity mismatch',1; DROP DATABASE [$($plan.Destination)]; IF DB_ID(N'$($plan.Destination)') IS NOT NULL THROW 51000,'Cleanup failed',1; SELECT 'DEST_REMOVED';" 'DEST_REMOVED'
    if((Read-SourceFingerprint $plan.Source $plan.SourceData $plan.SourceLog) -cne $schema){throw 'SOURCE_CHANGED'}
    Require-Sql $plan.Source "SET NOCOUNT ON; IF DB_NAME()<>N'$($plan.Source)' THROW 51000,'Identity mismatch',1; DBCC CHECKDB (N'$($plan.Source)') WITH NO_INFOMSGS, ALL_ERRORMSGS; SELECT 'SOURCE_INTEGRITY_OK';" 'SOURCE_INTEGRITY_OK' 120
    Match-Artifact $artifact (Artifact);Receipt 'ROLLBACK_CLEANUP' $artifact.Hash $artifact.Bytes $schema
    $succeeded=$true
}catch{
    # No raw errors, commands, paths, passwords, environment, or Docker logs.
    $candidate=$_.Exception.Message
    $allowed=@('RESOURCE_GUARD','CPU_HIGH','RAM_LOW','DISK_LOW','ACTION_PRESENT','IDLE_SET_CHANGED','IDLE_CHANGED','IDLE_BUSY','CONTEXT','DOCKER_OVERRIDE','IMAGE_MISMATCH','PRIVATE_EXISTS','PRIVATE_ACL','PRIVATE_FILE_ACL','PRIVATE_REPARSE','PRIVATE_FILE','NETWORK_OWNERSHIP','CONTAINER_OWNERSHIP','CONTAINER_NETWORK','CONTAINER_NETWORK_MODE','CONTAINER_MOUNT','VOLUME_OWNERSHIP','NETWORK_MEMBERSHIP','VOLUME_CONSUMERS','TLS_STARTUP_TIMEOUT','UNEXPECTED_TLS_NEGATIVE','WRONG_SAN_NOT_REJECTED','TRUSTED_TLS_FAILED','IDENTITY_FAILED','IDENTITY_GATE','BACKUP_FAILED','VERIFY_FAILED','RESTORE_FAILED','HEADER_FAILED','FILELIST_FAILED','SQL_MARKER_FAILED','FINGERPRINT_FAILED','ARTIFACT_CHANGED','SOURCE_CHANGED','RESTORE_SCHEMA_MISMATCH','CERT_SAN_NEGATIVE','TOOL_MISSING','VOLUME_PREEXISTS_OR_UNKNOWN','ENDPOINT_PLAN_HASH','ENDPOINT_IDS','ENDPOINT_ID_MISMATCH','ENDPOINT_HOST','ENDPOINT_ALIASES','ENDPOINT_ALIAS_SQL','ENDPOINT_ALIAS_CLIENT','ENDPOINT_IPV4','ENDPOINT_SUBNET','ENDPOINT_PREFIX','ENDPOINT_NETWORK_PREFIX','ENDPOINT_CONTAINER_PREFIX_SQL','ENDPOINT_CONTAINER_PREFIX_CLIENT','ENDPOINT_MEMBER_CIDR_SQL','ENDPOINT_MEMBER_CIDR_CLIENT','ENDPOINT_DEFAULT_GATEWAY_SQL','ENDPOINT_DEFAULT_GATEWAY_CLIENT','ENDPOINT_PRIVATE_NETWORK','ENDPOINT_MEMBERS','ENDPOINT_IPAM','ENDPOINT_RECORD','ENDPOINT_BINDING','ENDPOINT_BINDING_CHANGED','ENDPOINT_IPV6_NETWORK','ENDPOINT_IPV6_MEMBER','ENDPOINT_IPV6_GLOBAL','ENDPOINT_IPV6_PREFIX','ENDPOINT_IPV6_GATEWAY','ENDPOINT_IPV6_IPAM')
    if($candidate -cin $allowed){$failureCode=$candidate}
    Write-Output "BLOCKED: $stage / $failureCode"
}finally{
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
if($succeeded -and $clean -and $receipts.Count -eq 6){
    [pscustomobject]@{State='SYNTHETIC_SQL_FIXTURE_PASSED';Run=$plan.Run;CreatedUtc=$began;PlanSha256=$planHash;Image=$SqlImageId;CaSha256=$caHash;BackupSetGuid=$header.BackupSetGuid;FamilyGuid=$header.FamilyGuid;Receipts=@($receipts.ToArray());FirstGuard=$firstGuard;LastGuard=$lastGuard;TlsLoginVerified=$tlsLoginVerified;InstanceIdentityVerified=$instanceIdentityVerified;EndpointBindingVerified=$endpointBindingVerified;EndpointBindingSha256=$endpointBindingSha256;CleanupConfirmed=$true;OperationalBackupVerified=$false;CanOperate=$false}|ConvertTo-Json -Depth 6 -Compress
    exit 0
}
[pscustomobject]@{State='SYNTHETIC_SQL_FIXTURE_BLOCKED';Stage=$stage;FailureCode=$failureCode;IdleDiagnostic=$idleDiagnostic;FirstGuard=$firstGuard;LastGuard=$lastGuard;TlsDiagnostic=$tlsDiagnostic;IdentityDiagnostic=$identityDiagnostic;TlsLoginVerified=$tlsLoginVerified;InstanceIdentityVerified=$instanceIdentityVerified;EndpointBindingVerified=$endpointBindingVerified;EndpointBindingSha256=$endpointBindingSha256;CleanupConfirmed=$clean;OperationalBackupVerified=$false;CanOperate=$false}|ConvertTo-Json -Compress
exit 2
