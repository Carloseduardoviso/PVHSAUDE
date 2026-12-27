$ErrorActionPreference='Stop'
$p=Join-Path $PSScriptRoot 'PvhSqlHealthTrustFixture.Guards.psm1'
if(!(Test-Path -LiteralPath $p -PathType Leaf)){Write-Host 'RED_FEATURE_MISSING: PvhSqlHealthTrustFixture.Guards';exit 1}
Import-Module $p -Force
$script:n=0
function Check([bool]$condition,[string]$name){if(!$condition){throw "ASSERTION_FAILED $name"};$script:n++}
function Deny([scriptblock]$code,[string]$name){$bad=$false;try{$null=& $code}catch{$bad=$true;Check ($_.Exception.Message -cmatch '^PVH_HEALTH_[A-Z_]+$') ('redacted '+$name)};Check $bad $name}
$run='0123456789abcdef0123456789abcdef';$plan=New-PvhSqlHealthPlan ([guid]$run)
Check ($plan.Run -ceq $run -and $plan.Alias -ceq 'sqlserver' -and $plan.WrongAlias -ceq "wrong-$run.fixture.invalid") 'exact SAN and wrong alias'
Check ($plan.HealthLogin -ceq "pvh_health_$run" -and $plan.DataVolume -ceq "pvh-health-data-$run" -and $plan.SecretVolume -ceq "pvh-health-secret-$run") 'owned identifiers'
Deny {New-PvhSqlHealthPlan ([guid]::Empty)} 'empty GUID'
$base='sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f'
$good="$base|linux|amd64|"+'"mssql"|["/opt/mssql/bin/launch_sqlservr.sh"]|["/opt/mssql/bin/sqlservr"]'
Check (Test-PvhSqlHealthImageIdentity $good $base) 'exact image identity'
foreach($bad in @($good.Replace('"mssql"','"0"'),$good.Replace('launch_sqlservr.sh','foreign.sh'),$good.Replace('bin/sqlservr','bin/foreign'),$good.Replace('amd64','arm64'),$good.Replace('linux','windows'))){Check (!(Test-PvhSqlHealthImageIdentity $bad $base)) 'reject image drift'}
$cmd=Get-PvhSqlHealthCommand
Check ($cmd.Contains('-S tcp:sqlserver,1433') -and $cmd.Contains('-d master -N -b -l 5 -t 5') -and $cmd.Contains('SELECT 1;') -and $cmd.Contains('/run/secrets/pvh_tls_health_password') -and $cmd.Contains('>/dev/null 2>&1') -and $cmd -notmatch '(?:^|\s)-[CP](?:\s|$)') 'strict fixed health command'
$neg=Get-PvhSqlHealthDiagnosticCommand $plan $true
Check ($neg.Contains("tcp:$($plan.WrongAlias),1433") -and !$neg.Contains('>/dev/null 2>&1') -and $neg -notmatch '(?:^|\s)-[CP](?:\s|$)') 'wrong SAN only scoped diagnostic'
$ca='Sqlcmd: Error: Microsoft ODBC Driver 18 for SQL Server : SSL Provider: error:0A000086:SSL routines::certificate verify failed:self-signed certificate.'
$san='Sqlcmd: Error: Microsoft ODBC Driver 18 for SQL Server : SSL Provider: error:0A000086:SSL routines::certificate verify failed:subject name does not match host name.'
Check (Test-PvhSqlHealthNegative 'CA' 1 $ca) 'specific CA negative'
Check (Test-PvhSqlHealthNegative 'SAN' 1 $san) 'specific SAN negative'
foreach($bad in @('Login timeout expired','Login failed','certificate verify failed',($ca+' Login failed'),($san+' Login timeout expired'),($ca+' '+$san),'other error')){Check (!(Test-PvhSqlHealthNegative 'CA' 1 $bad)) 'reject generic/mixed CA';Check (!(Test-PvhSqlHealthNegative 'SAN' 1 $bad)) 'reject generic/mixed SAN'}
Check (!(Test-PvhSqlHealthNegative 'SAN' 1 $ca) -and !(Test-PvhSqlHealthNegative 'CA' 1 $san) -and !(Test-PvhSqlHealthNegative 'CA' 0 $ca)) 'negative type and exit strict'
$nid='a'*64;$sid='b'*64;$cid='c'*64;$se='d'*64;$ce='e'*64
$s=@{Id=$sid;NetworkId=$nid;Endpoint=$se;Ip='172.18.0.2';Prefix=24;Gateway='""';Aliases=@('sqlserver',$plan.WrongAlias);IPv6='""';IPv6Prefix='0';IPv6Gateway='""';Ipam='null';Host=$plan.SqlHost}
$c=@{Id=$cid;NetworkId=$nid;Endpoint=$ce;Ip='172.18.0.3';Prefix=24;Gateway='""';Aliases=@($plan.ClientHost);IPv6='""';IPv6Prefix='0';IPv6Gateway='""';Ipam='null';Host=$plan.ClientHost}
$members=("$sid|$se|172.18.0.2/24|"+'""'+[char]10+"$cid|$ce|172.18.0.3/24|"+'""')
function Bind($sql=$s,$client=$c,$memberText=$members,$net=$nid,$subnet='172.18.0.0/24',$gateway='172.18.0.1',$ipv6='false'){New-PvhSqlHealthBinding -Plan $plan -NetworkId $net -Sql $sql -Client $client -Members $memberText -Subnet $subnet -Gateway $gateway -EnableIPv6 $ipv6}
$b=Bind
Check ($b.SqlIp -ceq '172.18.0.2' -and $b.ClientIp -ceq '172.18.0.3' -and $b.BindingSha256 -cmatch '^[A-F0-9]{64}$') 'owned exact endpoints'
foreach($change in @(@{Ip='8.8.8.8'},@{Ip='172.018.0.2'},@{Ip='172.18.0.1'},@{Ip='172.18.1.2'},@{Gateway='"172.18.0.1"'},@{Aliases=@('sqlserver','external')},@{Aliases=@('sqlserver','sqlserver')},@{IPv6='"::1"'},@{Ipam='{"IPv6Address":"::1"}'},@{Host='foreign'},@{NetworkId=('f'*64)},@{Endpoint=$ce})){ $bad=$s.Clone();foreach($k in $change.Keys){$bad[$k]=$change[$k]};Deny {Bind $bad} 'endpoint mutation denied' }
Deny {Bind $s $c ($members+[char]10+('f'*64)+'|'+('9'*64)+'|172.18.0.4/24|""')} 'foreign membership denied'
Deny {Bind $s $c $members $nid '8.8.8.0/24' '8.8.8.1'} 'public network denied'
Deny {Bind $s $c $members $nid '172.18.0.0/24' '172.18.0.1' 'true'} 'IPv6 denied'
Write-Host "PURE_SQL_HEALTH_TRUST_GUARDS_PASSED $script:n"
