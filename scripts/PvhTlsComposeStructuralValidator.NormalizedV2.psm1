# Pure validator for one sanitized Compose fixture only. No files, Docker, SQL, network or subprocesses.
Set-StrictMode -Version Latest
function Fail-PvhCompose([string]$Code){throw ('PVH_TLS_COMPOSE_'+$Code)}
function Read-PvhComposeJson([string]$Text,[int]$Limit){
 if([string]::IsNullOrEmpty($Text) -or $Text.Length -gt $Limit){Fail-PvhCompose 'SIZE'}
 $options=[System.Text.Json.JsonDocumentOptions]::new()
 $options.MaxDepth=24
 try{return [System.Text.Json.JsonDocument]::Parse($Text,$options)}
 catch{Fail-PvhCompose 'JSON'}
}
function Assert-PvhComposeJsonShape([System.Text.Json.JsonElement]$Element,[ref]$Count){
 $Count.Value++
 if($Count.Value -gt 4096){Fail-PvhCompose 'JSON_LIMIT'}
 switch($Element.ValueKind){
  'Object' {
   $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
   foreach($p in $Element.EnumerateObject()){
    if($p.Name.Length -gt 256 -or !$names.Add($p.Name)){Fail-PvhCompose 'JSON_PROPERTY'}
    Assert-PvhComposeJsonShape $p.Value $Count
   }
  }
  'Array' {
   if($Element.GetArrayLength() -gt 128){Fail-PvhCompose 'JSON_LIMIT'}
   foreach($v in $Element.EnumerateArray()){Assert-PvhComposeJsonShape $v $Count}
  }
  'String' {if($Element.GetString().Length -gt 8192){Fail-PvhCompose 'JSON_LIMIT'}}
  'Number' {if($Element.GetRawText().Length -gt 24){Fail-PvhCompose 'JSON_LIMIT'}}
  'True' {}
  'False' {}
  'Null' {}
  default {Fail-PvhCompose 'JSON_SHAPE'}
 }
}
function Compare-PvhComposeJson([System.Text.Json.JsonElement]$Expected,[System.Text.Json.JsonElement]$Actual,[string]$Path){
 if($Expected.ValueKind -ne $Actual.ValueKind){return $false}
 switch($Expected.ValueKind){
  'Object' {
   $expectedProperties=@($Expected.EnumerateObject())
   $actualProperties=@($Actual.EnumerateObject())
   if($expectedProperties.Count -ne $actualProperties.Count){return $false}
   foreach($p in $expectedProperties){
    $other=[System.Text.Json.JsonElement]::new()
    if(!$Actual.TryGetProperty([string]$p.Name,[ref]$other) -or !(Compare-PvhComposeJson $p.Value $other ($Path+'.'+$p.Name))){return $false}
   }
   return $true
  }
  'Array' {
   if($Expected.GetArrayLength() -ne $Actual.GetArrayLength()){return $false}
   for($i=0;$i -lt $Expected.GetArrayLength();$i++){
    if(!(Compare-PvhComposeJson $Expected[$i] $Actual[$i] ($Path+'['+$i+']'))){return $false}
   }
   return $true
  }
  'String' {
   $e=$Expected.GetString();$a=$Actual.GetString()
   if($e -ceq $a){return $true}
   if($Path -cin @('BASELINE.services.sqlserver.healthcheck.start_period','CANDIDATE.services.sqlserver.healthcheck.start_period') -and $e -ceq '90s'){
    return $a -cin @('1m30s','90000ms')
   }
   if($Path -cin @('BASELINE.services.api.build.context','BASELINE.services.migrator.build.context') -and $e -cmatch '^[A-Z]:/'){
    # Compare to the already-validated exact fixture root only; no path resolution or case folding.
    return $a.Replace([char]92,[char]47) -ceq $e
   }
   return $false
  }
  'Number' {return $Expected.GetRawText() -ceq $Actual.GetRawText()}
  'True' {return $true}
  'False' {return $true}
  'Null' {return $true}
  default {return $false}
 }
}
function Assert-PvhComposeRoot([string]$Root){
 if($Root.Length -gt 512 -or $Root -cnotmatch '^[A-Z]:/(?:[A-Za-z0-9_. -]+/)*tests/PvhTlsComposeStructuralFixture$'){Fail-PvhCompose 'FIXTURE_ROOT'}
 foreach($segment in $Root.Split('/')){
  if($segment -cin @('.','..') -or $segment.EndsWith('.') -or $segment.EndsWith(' ') -or
     $segment -match '^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)'){Fail-PvhCompose 'FIXTURE_ROOT'}
 }
}
function Get-PvhComposeImage([string]$Name){
 $id=@{sqlserver='1';api='2';migrator='3';web='4';caddy='5';bootstrap='6'}[$Name]
 return 'fixture.invalid/pvh-'+$Name+'@sha256:'+($id*64)
}
function Get-PvhComposeNetwork([string]$Name){return @{fixture=@{aliases=@($Name)}}}
function Get-PvhComposeDepends([string]$Name){
 $condition='service_healthy';if($Name -cin @('db-bootstrap','migrator')){$condition='service_completed_successfully'}
 return @{$Name=@{condition=$condition;required=$true}}
}
function Get-PvhComposeConnection([string]$Login,[bool]$Strict){
 $encrypt='False';$trust='True';if($Strict){$encrypt='True';$trust='False'}
 return 'Server=sqlserver,1433;Database=PVHComposeFixture_0123456789abcdef0123456789abcdef;User Id='+$Login+';Password=synthetic_fixture_only_123;Encrypt='+$encrypt+';TrustServerCertificate='+$trust
}
function New-PvhComposeExpected([string]$Root,[bool]$IsCandidate){
 $project='pvh_tls_structural_fixture'
 $finance=@{
  Asaas__Enabled='false';Asaas__Production__RuntimeEnabled='false'
  Asaas__SandboxWritesEnabled='false';Asaas__SandboxCheckoutEnabled='false';Asaas__SandboxPublicCheckoutEnabled='false'
  Asaas__SandboxMensalidadeCheckoutEnabled='false';Asaas__SandboxSegundaViaBeneficiarioEnabled='false'
  Asaas__SandboxWebhooksEnabled='false';Asaas__SandboxFinancialPostingEnabled='false';Asaas__SandboxWorkerEnabled='false';Asaas__SandboxReadProbeEnabled='false'
 }
 $apiEnv=@{
  ASPNETCORE_ENVIRONMENT='Production';ConnectionStrings__DefaultConnection=Get-PvhComposeConnection 'pvh_compose_api' $false
  Database__AutoMigrateOnStartup='true';Asaas__AllowAutomaticMigrations='true'
 }
 foreach($key in $finance.Keys){$apiEnv[$key]=$finance[$key]}
 $services=@{
  sqlserver=@{
   image=Get-PvhComposeImage 'sqlserver';restart='no'
   environment=@{ACCEPT_EULA='Y';MSSQL_PID='Developer';MSSQL_SA_PASSWORD='synthetic_fixture_only_123'}
   volumes=@(
    @{type='volume';source='sql_data';target='/var/opt/mssql';volume=@{}}
    @{type='volume';source='sql_backups';target='/var/opt/mssql/backups';volume=@{}}
   )
   networks=Get-PvhComposeNetwork 'sqlserver'
   healthcheck=@{test=@('CMD-SHELL','echo LEGACY_HEALTH_NEGATIVE_CONTROL -C');interval='15s';timeout='12s';retries=10;start_period='90s'}
  }
  'db-bootstrap'=@{
   image=Get-PvhComposeImage 'bootstrap';restart='no';command=@('echo','LEGACY_BOOTSTRAP_MUST_NOT_RUN')
   depends_on=Get-PvhComposeDepends 'sqlserver';networks=Get-PvhComposeNetwork 'db-bootstrap'
  }
  migrator=@{
   build=@{context=$Root;dockerfile='Dockerfile.invalid'};restart='no';command=@('echo','LEGACY_MIGRATOR_MUST_NOT_RUN')
   environment=@{ConnectionStrings__DefaultConnection=Get-PvhComposeConnection 'pvh_compose_migrator' $false}
   depends_on=Get-PvhComposeDepends 'db-bootstrap';networks=Get-PvhComposeNetwork 'migrator'
  }
  api=@{
   build=@{context=$Root;dockerfile='Dockerfile.invalid'};restart='no';environment=$apiEnv
   depends_on=Get-PvhComposeDepends 'migrator';networks=Get-PvhComposeNetwork 'api'
   healthcheck=@{test=@('CMD','echo','SYNTHETIC_API_HEALTH');interval='15s';timeout='5s';retries=3}
  }
  web=@{image=Get-PvhComposeImage 'web';restart='no';depends_on=Get-PvhComposeDepends 'api';networks=Get-PvhComposeNetwork 'web'}
  caddy=@{image=Get-PvhComposeImage 'caddy';restart='no';depends_on=Get-PvhComposeDepends 'web';networks=Get-PvhComposeNetwork 'caddy'}
 }
 $model=@{
  name=$project;services=$services
  networks=@{fixture=@{name=($project+'_fixture');internal=$true;ipam=@{}}}
  volumes=@{sql_data=@{name=($project+'_sql_data')};sql_backups=@{name=($project+'_sql_backups')}}
 }
 # Explicit null represents the observed unchanged default-image command/entrypoint.
 foreach($svc in @('sqlserver','api','web','caddy')){
  $services[$svc]['command']=$null;$services[$svc]['entrypoint']=$null
 }
 foreach($svc in @('db-bootstrap','migrator')){$services[$svc]['entrypoint']=$null}
 if($IsCandidate){
  $sql=$services.sqlserver;$sql.pull_policy='never'
  $sql.volumes+=@(
   @{type='bind';source=($Root+'/mssql.conf.fixture');target='/var/opt/mssql/mssql.conf';read_only=$true;bind=@{create_host_path=$false}}
   @{type='bind';source=($Root+'/leaf.crt.fixture');target='/var/opt/mssql/pvh-server.crt';read_only=$true;bind=@{create_host_path=$false}}
   @{type='bind';source=($Root+'/leaf.key.fixture');target='/var/opt/mssql/pvh-server.key';read_only=$true;bind=@{create_host_path=$false}}
  )
  $sql.environment.PVH_SQL_HEALTH_LOGIN='pvh_compose_health'
  $sql.secrets=@(@{source='pvh_tls_health_password';target='pvh_tls_health_password'})
  $health='set -eu; test -n "$$PVH_SQL_HEALTH_LOGIN"; test -s /run/secrets/pvh_tls_health_password; export SQLCMDPASSWORD="$$(cat /run/secrets/pvh_tls_health_password)"; exec /opt/mssql-tools18/bin/sqlcmd -S tcp:sqlserver,1433 -U "$$PVH_SQL_HEALTH_LOGIN" -d master -N -b -l 5 -t 5 -Q ''SET NOCOUNT ON; SELECT 1;'' >/dev/null 2>&1'
  $sql.healthcheck.test=@('CMD-SHELL',$health)
  $services.'db-bootstrap'.image=Get-PvhComposeImage 'sqlserver'
  foreach($name in @('db-bootstrap','migrator')){
   $svc=$services[$name];$svc.pull_policy='never';$svc.entrypoint=@('/bin/sh','-c','exit 86');$svc.command=@()
  }
  $null=$services.migrator.Remove('build');$services.migrator.image=Get-PvhComposeImage 'migrator'
  $services.migrator.environment.ConnectionStrings__DefaultConnection=Get-PvhComposeConnection 'pvh_compose_migrator' $true
  $null=$services.api.Remove('build');$services.api.image=Get-PvhComposeImage 'api';$services.api.pull_policy='never'
  $services.api.environment.ConnectionStrings__DefaultConnection=Get-PvhComposeConnection 'pvh_compose_api' $true
  $services.api.environment.Database__AutoMigrateOnStartup='false';$services.api.environment.Asaas__AllowAutomaticMigrations='false'
  $model.secrets=@{pvh_tls_health_password=@{file=($Root+'/health-only.fixture');name='pvh_tls_structural_fixture_pvh_tls_health_password'}}
 }
 return $model
}
function Test-PvhTlsComposeStructure {
 [CmdletBinding()]
 param(
  [Parameter(Mandatory)][string]$BaselineJson,
  [Parameter(Mandatory)][string]$CandidateJson,
  [Parameter(Mandatory)][string]$TargetPlanJson,
  [Parameter(Mandatory)][string]$FixtureRoot
 )
 $documents=[Collections.Generic.List[System.Text.Json.JsonDocument]]::new()
 try{
  Assert-PvhComposeRoot $FixtureRoot
  $baseline=Read-PvhComposeJson $BaselineJson 131072;$documents.Add($baseline)
  $candidate=Read-PvhComposeJson $CandidateJson 131072;$documents.Add($candidate)
  $plan=Read-PvhComposeJson $TargetPlanJson 4096;$documents.Add($plan)
  foreach($doc in @($baseline,$candidate,$plan)){
   $count=0;Assert-PvhComposeJsonShape $doc.RootElement ([ref]$count)
  }
  # Independently fixed literal model, not caller-supplied baseline authority.
  $expectedBase=Read-PvhComposeJson (ConvertTo-Json -InputObject (New-PvhComposeExpected $FixtureRoot $false) -Depth 24 -Compress) 131072
  $documents.Add($expectedBase)
  $expectedCandidate=Read-PvhComposeJson (ConvertTo-Json -InputObject (New-PvhComposeExpected $FixtureRoot $true) -Depth 24 -Compress) 131072
  $documents.Add($expectedCandidate)
  $expectedPlan=Read-PvhComposeJson '[["up","--detach","--no-deps","--no-build","--pull","never","sqlserver"],["up","--detach","--no-deps","--no-build","--pull","never","api"]]' 4096
  $documents.Add($expectedPlan)
  if(!(Compare-PvhComposeJson $expectedBase.RootElement $baseline.RootElement 'BASELINE')){Fail-PvhCompose 'BASELINE_MODEL'}
  if(!(Compare-PvhComposeJson $expectedCandidate.RootElement $candidate.RootElement 'CANDIDATE')){Fail-PvhCompose 'CANDIDATE_MODEL'}
  if(!(Compare-PvhComposeJson $expectedPlan.RootElement $plan.RootElement 'TARGET')){Fail-PvhCompose 'TARGET_PLAN'}
  return [pscustomobject]@{SyntheticStructureVerified=$true;TargetPlanVerified=$true;ServiceCount=6;LiveVerified=$false;CanOperate=$false}
 }catch{
  if($_.Exception.Message -cmatch '^PVH_TLS_COMPOSE_[A-Z_]+$'){throw $_.Exception.Message}
  Fail-PvhCompose 'INVALID'
 }finally{
  foreach($doc in $documents){$doc.Dispose()}
 }
}
Export-ModuleMember -Function Test-PvhTlsComposeStructure
