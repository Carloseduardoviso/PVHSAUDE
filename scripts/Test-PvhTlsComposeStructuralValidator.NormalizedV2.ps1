$ErrorActionPreference='Stop'
$module=Join-Path $PSScriptRoot 'PvhTlsComposeStructuralValidator.NormalizedV2.psm1'
if(!(Test-Path -LiteralPath $module -PathType Leaf)){Write-Host 'RED_FEATURE_MISSING: PvhTlsComposeStructuralValidator.NormalizedV2';exit 1}
$legacy=Join-Path $PSScriptRoot 'PvhTlsComposeStructuralValidator.psm1'
if((Get-FileHash -LiteralPath $legacy).Hash -cne '820968E9845B1D89693E5DDD879A34CF8E5260B32860E46F00136A35BC127443'){throw 'LEGACY_PIN'}
$dir=Join-Path (Split-Path -Parent $PSScriptRoot) 'tests/PvhTlsComposeStructuralFixtureRevision'
$fixtureRoot='C:/FixtureOnly/tests/PvhTlsComposeStructuralFixture'
$baselinePath=Join-Path $dir 'normalized-baseline-v2.json';$candidatePath=Join-Path $dir 'normalized-candidate-v2.json'
if((Get-FileHash -LiteralPath $baselinePath).Hash -cne 'E5FA842113225876DCFCEE7F23F4D3B24B061BF84D40FA760FD4EB436ADA422B' -or
   (Get-FileHash -LiteralPath $candidatePath).Hash -cne '368ABA42141F741FD28A315B530195704F34F7CF089265B4B57DFE45B8789597'){throw 'MODEL_FIXTURE_PIN'}
$base=[IO.File]::ReadAllText($baselinePath).Replace('__FIXTURE_ROOT__',$fixtureRoot)
$candidate=[IO.File]::ReadAllText($candidatePath).Replace('__FIXTURE_ROOT__',$fixtureRoot)
$plan='[["up","--detach","--no-deps","--no-build","--pull","never","sqlserver"],["up","--detach","--no-deps","--no-build","--pull","never","api"]]'
$script:checks=0
function Check([bool]$ok,[string]$name){if(!$ok){throw "ASSERTION_FAILED $name"};$script:checks++}
function Probe([string]$b=$base,[string]$c=$candidate,[string]$p=$plan,[string]$root=$fixtureRoot){
 Test-PvhTlsComposeStructure -BaselineJson $b -CandidateJson $c -TargetPlanJson $p -FixtureRoot $root
}
function Deny([scriptblock]$action,[string]$name){
 $failed=$false;try{$null=& $action}catch{$failed=$true;Check ($_.Exception.Message -cmatch '^PVH_TLS_COMPOSE_[A-Z_]+$') ('redacted '+$name)}
 Check $failed $name
}
function Mutate([scriptblock]$mutator,[string]$name){
 $b=ConvertFrom-Json -InputObject $base -Depth 24 -AsHashtable
 $c=ConvertFrom-Json -InputObject $candidate -Depth 24 -AsHashtable
 $null=& $mutator $b $c
 Deny {Probe (ConvertTo-Json -InputObject $b -Depth 24 -Compress) (ConvertTo-Json -InputObject $c -Depth 24 -Compress)} $name
}
Import-Module $legacy -Force
Deny {Probe} 'legacy rejects observed normalization'
Remove-Module PvhTlsComposeStructuralValidator -Force
Import-Module $module -Force
$r=Probe
Check ($r.SyntheticStructureVerified -and $r.TargetPlanVerified -and !$r.LiveVerified -and !$r.CanOperate -and $r.ServiceCount -eq 6) 'synthetic structure only'
Check ((ConvertTo-Json $r -Depth 4 -Compress) -cnotmatch 'synthetic_fixture_only|Password=|FixtureOnly|fixture.invalid') 'no input paths or synthetic values in receipt'
$b=ConvertFrom-Json -InputObject $base -Depth 24 -AsHashtable
$c=ConvertFrom-Json -InputObject $candidate -Depth 24 -AsHashtable
$orderedBase=[ordered]@{};foreach($key in @($b.Keys|Sort-Object -Descending)){$orderedBase[$key]=$b[$key]}
$orderedCandidate=[ordered]@{};foreach($key in @($c.Keys|Sort-Object -Descending)){$orderedCandidate[$key]=$c[$key]}
$r=Probe (ConvertTo-Json -InputObject $orderedBase -Depth 24 -Compress) (ConvertTo-Json -InputObject $orderedCandidate -Depth 24 -Compress)
Check ($r.SyntheticStructureVerified -and !$r.CanOperate) 'JSON object order not semantic'
# Negative cases: one concrete structural conflict per case, no actual Docker or SQL.
Mutate {param($b,$c)$c.name='foreign'} 'foreign project'
Mutate {param($b,$c)$c.services['unknown']=@{image='fixture.invalid/unknown'}} 'extra service'
Mutate {param($b,$c)$null=$c.services.Remove('web')} 'missing service'
Mutate {param($b,$c)$c.services.api.build=@{context='.'}} 'inherited API build'
Mutate {param($b,$c)$c.services.migrator.build=@{context='.'}} 'inherited migrator build'
Mutate {param($b,$c)$c.services.api.image='fixture.invalid/pvh-api:latest'} 'mutable API image'
Mutate {param($b,$c)$c.services.sqlserver.pull_policy='always'} 'SQL pull enabled'
Mutate {param($b,$c)$null=$c.services.api.Remove('pull_policy')} 'missing API pull fence'
Mutate {param($b,$c)$c.services['db-bootstrap'].entrypoint=@('/bin/sh','-c','echo LEGACY_BOOTSTRAP_MUST_NOT_RUN')} 'bootstrap entrypoint inherited'
Mutate {param($b,$c)$c.services['db-bootstrap'].command=@('echo','LEGACY_BOOTSTRAP_MUST_NOT_RUN')} 'bootstrap command inherited'
Mutate {param($b,$c)$c.services.migrator.entrypoint=@('/bin/sh','-c','echo LEGACY_MIGRATOR_MUST_NOT_RUN')} 'migrator entrypoint inherited'
Mutate {param($b,$c)$c.services.migrator.command=@('echo','LEGACY_MIGRATOR_MUST_NOT_RUN')} 'migrator command inherited'
Mutate {param($b,$c)$c.services.migrator.restart='always'} 'migrator restart'
Mutate {param($b,$c)$c.services.api.environment.Database__AutoMigrateOnStartup='true'} 'startup migration enabled'
Mutate {param($b,$c)$null=$c.services.api.environment.Remove('Database__AutoMigrateOnStartup')} 'startup migration default uncertain'
Mutate {param($b,$c)$c.services.api.environment.Asaas__AllowAutomaticMigrations='true'} 'Asaas migration enabled'
Mutate {param($b,$c)$c.services.api.environment.Asaas__Enabled='true'} 'financial master flag enabled'
Mutate {param($b,$c)$c.services.api.environment.Asaas__Production__RuntimeEnabled='true'} 'Production runtime enabled'
Mutate {param($b,$c)$c.services.api.environment.Asaas__SandboxWritesEnabled='true'} 'Sandbox writes enabled'
Mutate {param($b,$c)$c.services.api.environment['Database:AutoMigrateOnStartup']='true'} 'migration alias inherited'
Mutate {param($b,$c)$c.services.api.environment['ConnectionStrings:DefaultConnection']='unsafe_synthetic'} 'colon connection alias'
Mutate {param($b,$c)$c.services.api.environment['SQLCONNSTR_DefaultConnection']='unsafe_synthetic'} 'SQLCONNSTR alias'
Mutate {param($b,$c)$c.services.api.environment['CUSTOMCONNSTR_DefaultConnection']='unsafe_synthetic'} 'CUSTOMCONNSTR alias'
Mutate {param($b,$c)$c.services.api.environment['DOTNET_ENVIRONMENT']='Development'} 'alternate environment alias'
Mutate {param($b,$c)$c.services.api.environment.ConnectionStrings__DefaultConnection=$c.services.api.environment.ConnectionStrings__DefaultConnection.Replace('Encrypt=True','Encrypt=False')} 'unencrypted API connection'
Mutate {param($b,$c)$c.services.api.environment.ConnectionStrings__DefaultConnection=$c.services.api.environment.ConnectionStrings__DefaultConnection.Replace('TrustServerCertificate=False','TrustServerCertificate=True')} 'trust bypass'
Mutate {param($b,$c)$c.services.api.environment.ConnectionStrings__DefaultConnection=$c.services.api.environment.ConnectionStrings__DefaultConnection.Replace('sqlserver,1433','foreign,1433')} 'foreign endpoint'
Mutate {param($b,$c)$c.services.api.environment.ConnectionStrings__DefaultConnection=$c.services.api.environment.ConnectionStrings__DefaultConnection.Replace('PVHComposeFixture_0123456789abcdef0123456789abcdef','master')} 'wrong database'
Mutate {param($b,$c)$c.services.api.environment.ConnectionStrings__DefaultConnection=$c.services.api.environment.ConnectionStrings__DefaultConnection.Replace('pvh_compose_api','pvh_compose_migrator')} 'wrong principal'
Mutate {param($b,$c)$c.services.migrator.environment.ConnectionStrings__DefaultConnection=$c.services.migrator.environment.ConnectionStrings__DefaultConnection.Replace('TrustServerCertificate=False','TrustServerCertificate=True')} 'migrator trust bypass'
Mutate {param($b,$c)$c.services.sqlserver.volumes[0].source='foreign_data'} 'wrong data mount'
Mutate {param($b,$c)$c.services.sqlserver.volumes[1].target='/var/opt/mssql/foreign'} 'wrong backup target'
Mutate {param($b,$c)$c.services.sqlserver.volumes[2].read_only=$false} 'writable TLS config mount'
Mutate {param($b,$c)$c.services.sqlserver.volumes[3].bind.create_host_path=$true} 'create TLS host path'
Mutate {param($b,$c)$c.services.sqlserver.volumes[4].source='C:/foreign/leaf.key.fixture'} 'foreign TLS key mount'
Mutate {param($b,$c)$c.services.sqlserver.volumes+=@(@{type='bind';source='C:/foreign';target='/mnt/foreign'})} 'extra SQL mount'
Mutate {param($b,$c)$c.services.api.volumes=@(@{type='bind';source='C:/foreign';target='/app'})} 'extra API mount'
Mutate {param($b,$c)$c.services.sqlserver.ports=@(@{target=1433;published='1433'})} 'host SQL port'
Mutate {param($b,$c)$c.services.api.ports=@(@{target=8080;published='8080'})} 'host API port'
Mutate {param($b,$c)$c.services.api.privileged=$true} 'privileged API'
Mutate {param($b,$c)$c.services.api.network_mode='host'} 'host network'
Mutate {param($b,$c)$c.services.sqlserver.networks.fixture.aliases+=@('external-sql')} 'extra alias'
Mutate {param($b,$c)$c.services.api.networks.foreign=@{aliases=@('api')}} 'extra network'
Mutate {param($b,$c)$c.networks.fixture.internal=$false} 'external connectivity'
Mutate {param($b,$c)$c.networks.fixture.external=$true} 'external network'
Mutate {param($b,$c)$c.volumes.sql_data.external=$true} 'external data volume'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.test[1]+=' -C'} 'TLS health bypass'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.test[1]=$c.services.sqlserver.healthcheck.test[1].Replace(' -N ',' ')} 'missing TLS health encryption'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.test[1]+=' -P synthetic_fixture_only'} 'password in health argv'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.test[1]=$c.services.sqlserver.healthcheck.test[1].Replace('SELECT 1','SELECT 2')} 'nonfixed health query'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.timeout='120s'} 'health timeout changed'
Mutate {param($b,$c)$c.services.sqlserver.secrets[0].source='foreign'} 'foreign secret source'
Mutate {param($b,$c)$c.secrets.pvh_tls_health_password.file='C:/foreign/health-only.fixture'} 'foreign secret path'
Mutate {param($b,$c)$c.services.api.depends_on=@{sqlserver=@{condition='service_healthy';required=$true}}} 'DAG changed'
Mutate {param($b,$c)$c.services.web.image='fixture.invalid/unreviewed:latest'} 'Web changed'
Mutate {param($b,$c)$c.services.caddy.environment=@{EXTRA='synthetic'}} 'Caddy changed'
Mutate {param($b,$c)$b.services.web.image='fixture.invalid/unreviewed:latest';$c.services.web.image='fixture.invalid/unreviewed:latest'} 'baseline and candidate forged together'
Mutate {param($b,$c)$b.services.sqlserver.volumes[0].source='foreign_data';$c.services.sqlserver.volumes[0].source='foreign_data'} 'baseline and candidate mount forged together'
Mutate {param($b,$c)$c['unexpected']=@{path='synthetic'}} 'unknown model root member'
Deny {Probe $base ('{"name":"duplicate",'+$candidate.Substring(1))} 'duplicate JSON key'
Deny {Probe $base ($candidate.Replace('"ASPNETCORE_ENVIRONMENT": "Production"','"ASPNETCORE_ENVIRONMENT": "Production", "aspnetcore_environment": "Production"'))} 'case collision JSON key'
Deny {Probe $base ($candidate+' {}')} 'trailing JSON'
Deny {Probe $base (' '+(' '*131073))} 'oversized model'
Deny {Probe $base $candidate '[["up","--detach","sqlserver"],["up","--detach","api"]]'} 'no-deps and no-build missing'
Deny {Probe $base $candidate '[["up","--detach","--no-deps","--no-build","--pull","never","migrator"]]'} 'migrator target'
Deny {Probe $base $candidate '[["up","--detach","--no-deps","--no-build","--pull","always","sqlserver"],["up","--detach","--no-deps","--no-build","--pull","never","api"]]'} 'target pull allowed'
Deny {Probe $base $candidate '[["up","--detach","--no-deps","--no-build","--pull","never","api"],["up","--detach","--no-deps","--no-build","--pull","never","sqlserver"]]'} 'target order reversed'
Deny {Probe $base $candidate $plan 'C:/foreign/config'} 'nonfixture root'

# Observed Compose normalization only: no new arbitrary defaults, no acceptance of null maintenance commands.
foreach($duration in @('90s','1m30s','90000ms')){
 $b=ConvertFrom-Json -InputObject $base -Depth 24 -AsHashtable
 $c=ConvertFrom-Json -InputObject $candidate -Depth 24 -AsHashtable
 $b.services.sqlserver.healthcheck.start_period=$duration
 $c.services.sqlserver.healthcheck.start_period=$duration
 $b.services.api.build.context=$fixtureRoot.Replace([char]47,[char]92)
 $b.services.migrator.build.context=$fixtureRoot.Replace([char]47,[char]92)
 $r=Probe (ConvertTo-Json -InputObject $b -Depth 24 -Compress) (ConvertTo-Json -InputObject $c -Depth 24 -Compress)
 Check ($r.SyntheticStructureVerified -and !$r.LiveVerified -and !$r.CanOperate) 'exact observed path and duration equivalence'
}
foreach($svc in @('sqlserver','api','web','caddy')){
 Mutate {param($b,$c)$b.services[$svc]['command']=@('unexpected')} ('baseline nonnull default command '+$svc)
 Mutate {param($b,$c)$b.services[$svc]['entrypoint']=@('unexpected')} ('baseline nonnull default entrypoint '+$svc)
 Mutate {param($b,$c)$c.services[$svc]['command']=@()} ('candidate default empty not null '+$svc)
 Mutate {param($b,$c)$c.services[$svc]['entrypoint']=@('unexpected')} ('candidate nonnull default entrypoint '+$svc)
 Mutate {param($b,$c)$null=$c.services[$svc].Remove('command')} ('candidate default command missing '+$svc)
}
foreach($svc in @('db-bootstrap','migrator')){
 Mutate {param($b,$c)$b.services[$svc]['entrypoint']=@('unexpected')} ('baseline nonnull default entrypoint '+$svc)
 Mutate {param($b,$c)$c.services[$svc]['command']=$null} ('candidate maintenance null command '+$svc)
 Mutate {param($b,$c)$c.services[$svc]['command']=''} ('candidate maintenance empty string not explicit array '+$svc)
 Mutate {param($b,$c)$null=$c.services[$svc].Remove('command')} ('candidate maintenance command absent '+$svc)
 Mutate {param($b,$c)$c.services[$svc]['entrypoint']=$null} ('candidate maintenance null sentinel '+$svc)
}
Mutate {param($b,$c)$b.services.sqlserver.healthcheck.start_period='91s'} 'unsafe baseline duration'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.start_period='1m31s'} 'unsafe candidate duration'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.start_period=90000} 'duration wrong type'
Mutate {param($b,$c)$c.services.sqlserver.healthcheck.start_period='90000'} 'duration no units'
Mutate {param($b,$c)$b.services.api.build.context=$fixtureRoot+'/../PvhTlsComposeStructuralFixture'} 'build context traversal'
Mutate {param($b,$c)$b.services.migrator.build.context=$fixtureRoot.ToLowerInvariant()} 'case ambiguous context path'
Mutate {param($b,$c)$b.services.api.build.context='C:/foreign/tests/PvhTlsComposeStructuralFixture'} 'different exact synthetic root'
Mutate {param($b,$c)$b.networks.fixture.ipam=@{driver='default'}} 'baseline IPAM not exact empty'
Mutate {param($b,$c)$c.networks.fixture.ipam=@{config=@(@{subnet='192.0.2.0/24'})}} 'candidate IPAM custom range'
Mutate {param($b,$c)$c.networks.fixture.ipam=$null} 'candidate IPAM null'
Mutate {param($b,$c)$c.secrets.pvh_tls_health_password.name='foreign'} 'secret unexpected generated name'
Mutate {param($b,$c)$null=$c.secrets.pvh_tls_health_password.Remove('name')} 'secret generated name absent'

Write-Host "PURE_TLS_COMPOSE_NORMALIZED_V2_PASSED $script:checks"
