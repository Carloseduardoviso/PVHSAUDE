# Pure guard helpers. No Docker, SQL, network, file writes, or subprocesses.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$prior=Join-Path $PSScriptRoot 'PvhSqlBackupRestoreFixture.Guards.psm1'
if((Get-FileHash -LiteralPath $prior).Hash -cne '04562A4FF1EA22D202ADD84A7FF2C5A3174DA47A1AB3216CF558BFC50B53A429'){throw 'PVH_HEALTH_PRIOR_PIN'}
Import-Module $prior -Force
function Fail-Health([string]$Code){throw ('PVH_HEALTH_'+$Code)}
function New-PvhSqlHealthPlan([guid]$Run){
 if($Run -eq [guid]::Empty){Fail-Health 'GUID'}
 $r=$Run.ToString('N')
 [pscustomobject]@{
  Run=$r;Alias='sqlserver';WrongAlias="wrong-$r.fixture.invalid";HealthLogin="pvh_health_$r"
  SqlHost=('pvh'+$r.Substring(0,12));ClientHost=('pvc'+$r.Substring(0,12))
  Network="pvh-health-net-$r";DataVolume="pvh-health-data-$r";SecretVolume="pvh-health-secret-$r"
  Prep="pvh-health-prep-$r";Client="pvh-health-client-$r";Base="pvh-health-base-$r";Candidate="pvh-health-candidate-$r"
  BaseTag="pvh-health-base:$r";TrustTag="pvh-health-trust:$r"
 }
}
function Assert-HealthPlan($Plan){
 if($null -eq $Plan -or $Plan.Run -cnotmatch '^[a-f0-9]{32}$' -or $Plan.Run -ceq ('0'*32)){Fail-Health 'PLAN'}
 $want=New-PvhSqlHealthPlan ([guid]$Plan.Run)
 foreach($p in $want.PSObject.Properties){if($Plan.PSObject.Properties.Name -cnotcontains $p.Name -or [string]$Plan.($p.Name) -cne [string]$p.Value){Fail-Health 'PLAN'}}
 if(@($Plan.PSObject.Properties).Count -ne @($want.PSObject.Properties).Count){Fail-Health 'PLAN'}
}
function Test-PvhSqlHealthImageIdentity([string]$Metadata,[string]$Id){
 if($Id -cnotmatch '^sha256:[a-f0-9]{64}$' -or $Id -ceq ('sha256:'+('0'*64))){return $false}
 return $Metadata -ceq ($Id+'|linux|amd64|"mssql"|["/opt/mssql/bin/launch_sqlservr.sh"]|["/opt/mssql/bin/sqlservr"]')
}
function Get-PvhSqlHealthCommand{
 return 'set -eu; test -n "$PVH_SQL_HEALTH_LOGIN"; test -s /run/secrets/pvh_tls_health_password; export SQLCMDPASSWORD="$(cat /run/secrets/pvh_tls_health_password)"; exec /opt/mssql-tools18/bin/sqlcmd -S tcp:sqlserver,1433 -U "$PVH_SQL_HEALTH_LOGIN" -d master -N -b -l 5 -t 5 -Q ''SET NOCOUNT ON; SELECT 1;'' >/dev/null 2>&1'
}
function Get-PvhSqlHealthDiagnosticCommand($Plan,[bool]$Wrong){
 Assert-HealthPlan $Plan
 $s=(Get-PvhSqlHealthCommand).Replace(' >/dev/null 2>&1','')
 if($Wrong){$s=$s.Replace('tcp:sqlserver,1433',('tcp:'+$Plan.WrongAlias+',1433'))}
 return $s
}
function Test-PvhSqlHealthNegative([string]$Kind,[int]$ExitCode,[string]$Text){
 if($ExitCode -eq 0 -or $Text.Length -gt 32768 -or $Kind -cnotin @('CA','SAN')){return $false}
 $phase=if($Kind -ceq 'CA'){'TLS_UNKNOWN_CA'}else{'TLS_WRONG_SAN'}
 $want=if($Kind -ceq 'CA'){'CERTIFICATE_REJECTED_CA'}else{'CERTIFICATE_REJECTED_NAME'}
 return (Get-PvhFixtureTlsDiagnostic $phase $ExitCode $Text).Category -ceq $want
}
function Convert-HealthIpv4([string]$Text){
 if($Text -cnotmatch '^(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})$'){Fail-Health 'IPV4'}
 $v=@($Text.Split('.')|ForEach-Object{[long]$_})
 if(@($v|Where-Object{$_ -gt 255}).Count){Fail-Health 'IPV4'}
 return [long]($v[0]*16777216+$v[1]*65536+$v[2]*256+$v[3])
}
function Assert-HealthEmptyIpam([string]$Json){
 if($Json.Length -lt 1 -or $Json.Length -gt 512){Fail-Health 'IPAM'}
 $doc=$null
 try{
  $doc=[System.Text.Json.JsonDocument]::Parse($Json)
  if($doc.RootElement.ValueKind -eq 'Null'){return}
  if($doc.RootElement.ValueKind -ne 'Object'){Fail-Health 'IPAM'}
  $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
  foreach($e in $doc.RootElement.EnumerateObject()){
   if(!$seen.Add($e.Name) -or $e.Name -cnotin @('IPv4Address','IPv6Address','LinkLocalIPs')){Fail-Health 'IPAM'}
   if($e.Value.ValueKind -eq 'Null'){continue}
   if($e.Name -ceq 'LinkLocalIPs'){
    if($e.Value.ValueKind -ne 'Array' -or $e.Value.GetArrayLength() -ne 0){Fail-Health 'IPAM'}
   }elseif($e.Value.ValueKind -ne 'String' -or $e.Value.GetString() -cne ''){Fail-Health 'IPAM'}
  }
 }catch{Fail-Health 'IPAM'}finally{if($doc){$doc.Dispose()}}
}
function New-PvhSqlHealthBinding {
 param($Plan,[string]$NetworkId,$Sql,$Client,[string]$Members,[string]$Subnet,[string]$Gateway,[string]$EnableIPv6)
 Assert-HealthPlan $Plan
 if($EnableIPv6 -cne 'false' -or $Members.Length -gt 1024){Fail-Health 'NETWORK'}
 try{
  foreach($entry in @($Sql,$Client)){
   $fields=@('Id','NetworkId','Endpoint','Ip','Prefix','Gateway','Aliases','IPv6','IPv6Prefix','IPv6Gateway','Ipam','Host')
   foreach($f in $fields){if(!$entry.ContainsKey($f)){Fail-Health 'ENDPOINT_SHAPE'}}
   if($entry.Count -ne $fields.Count -or $entry.NetworkId -cne $NetworkId -or $entry.Gateway -cne '""' -or $entry.IPv6 -cne '""' -or
      $entry.IPv6Prefix -cne '0' -or $entry.IPv6Gateway -cne '""'){Fail-Health 'ENDPOINT_SCOPE'}
   Assert-HealthEmptyIpam $entry.Ipam
  }
  $ids=@($NetworkId,$Sql.Id,$Client.Id,$Sql.Endpoint,$Client.Endpoint)
  if(@($ids|Where-Object{$_ -cnotmatch '^[a-f0-9]{64}$' -or $_ -ceq ('0'*64)}).Count -or @($ids|Sort-Object -Unique).Count -ne 5){Fail-Health 'IDS'}
  if($Sql.Host -cne $Plan.SqlHost -or $Client.Host -cne $Plan.ClientHost){Fail-Health 'HOST'}
  if($Sql.Aliases.Count -ne 2 -or @($Sql.Aliases|Where-Object{$_ -ceq $Plan.Alias}).Count -ne 1 -or
     @($Sql.Aliases|Where-Object{$_ -ceq $Plan.WrongAlias}).Count -ne 1 -or
     $Client.Aliases.Count -ne 1 -or $Client.Aliases[0] -cne $Plan.ClientHost){Fail-Health 'ALIASES'}
  if($Subnet -cnotmatch '^([^/]+)/([1-9][0-9]?)$'){Fail-Health 'SUBNET'}
  $netText=$Matches[1];$prefix=[int]$Matches[2]
  if($prefix -lt 8 -or $prefix -gt 30 -or $Sql.Prefix -ne $prefix -or $Client.Prefix -ne $prefix){Fail-Health 'PREFIX'}
  # Construct the two records individually; avoid array comma/+ precedence.
  $expected=@(("$($Sql.Id)|$($Sql.Endpoint)|$($Sql.Ip)/$prefix|"+'""'),("$($Client.Id)|$($Client.Endpoint)|$($Client.Ip)/$prefix|"+'""'))
  $lines=@($Members -split '\r?\n')
  if($lines.Count -ne 2 -or @($expected|Where-Object{$_ -cnotin $lines}).Count -or @($lines|Sort-Object -Unique).Count -ne 2){Fail-Health 'MEMBERS'}
  $network=Convert-HealthIpv4 $netText;$g=Convert-HealthIpv4 $Gateway;$si=Convert-HealthIpv4 $Sql.Ip;$ci=Convert-HealthIpv4 $Client.Ip
  $size=[long][math]::Pow(2,32-$prefix);$broadcast=$network+$size-1
  if($network%$size -ne 0 -or !(($network -ge 167772160 -and $broadcast -le 184549375) -or
    ($network -ge 2886729728 -and $broadcast -le 2887778303) -or ($network -ge 3232235520 -and $broadcast -le 3232301055))){Fail-Health 'PRIVATE_NETWORK'}
  if(@(@($g,$si,$ci)|Where-Object{$_ -le $network -or $_ -ge $broadcast}).Count -or @(@($g,$si,$ci)|Sort-Object -Unique).Count -ne 3){Fail-Health 'MEMBER_ADDRESS'}
  $canonical=@('PVH-HEALTH-BINDING-V1',$Plan.Run,$Plan.Alias,$Plan.WrongAlias,$NetworkId,$Sql.Id,$Client.Id,$Sql.Endpoint,$Client.Endpoint,$Subnet,$Gateway,$Sql.Ip,$Client.Ip,$prefix) -join '|'
  return [pscustomobject]@{SqlIp=$Sql.Ip;ClientIp=$Client.Ip;BindingSha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))}
 }catch{
  if($_.Exception.Message -cmatch '^PVH_HEALTH_[A-Z_]+$'){throw $_.Exception.Message}
  Fail-Health 'BINDING'
 }
}
Export-ModuleMember -Function New-PvhSqlHealthPlan,Test-PvhSqlHealthImageIdentity,Get-PvhSqlHealthCommand,Get-PvhSqlHealthDiagnosticCommand,Test-PvhSqlHealthNegative,New-PvhSqlHealthBinding
