param([switch]$Legacy)
$ErrorActionPreference='Stop'
$dir=$PSScriptRoot
$old=Join-Path $dir 'Invoke-PvhApiTlsCandidateFixture.MigrationBatches.ps1'
$new=Join-Path $dir 'Invoke-PvhApiTlsCandidateFixture.EfRuntimeIdentityV2.ps1'
$src=[IO.File]::ReadAllText($(if($Legacy){$old}else{$new}))
$checks=0
function Check([bool]$Condition,[string]$Name){if(!$Condition){throw "FAIL: $Name"};$script:checks++}
Check ($src.Contains('Get-PvhEfFixtureReceipt')) 'runner invokes actual EF runtime fixture'
Import-Module (Join-Path $dir 'PvhApiTlsCandidateFixture.MigrationBatches.psm1') -Force
Import-Module (Join-Path $dir 'PvhApiTlsCandidateFixture.EfRuntimeIdentityV2Guards.psm1') -Force
$sql='a'*64;$client='b'*64;$helper='c'*64;$sqlEp='d'*64;$clientEp='e'*64;$helperEp='f'*64
$before="$sql|$sqlEp|172.18.0.2/24`n$client|$clientEp|172.18.0.3/24"
$after="$before`n$helper|$helperEp|172.18.0.4/24"
function Probe($b,$a){Get-PvhEfFixtureHelperEndpoint $b $a $sql $client $helper '172.18.0.2' '172.18.0.3' 24 '172.18.0.1'}
$verified=Probe $before $after
Check ($verified.Ip -ceq '172.18.0.4' -and $verified.EndpointId -ceq $helperEp -and $verified.Prefix -eq 24) 'exact helper endpoint'
foreach($bad in @($after.Replace('172.18.0.4/24','172.18.0.1/24'),$after.Replace('172.18.0.4/24','172.18.0.2/24'),$after.Replace('172.18.0.4/24','172.18.1.4/24'),$after.Replace('172.18.0.4/24','172.18.0.4/25'),$after.Replace('172.18.0.4/24','8.8.8.8/24'),$after.Replace('172.18.0.4/24','172.018.0.4/24'),$after.Replace($helperEp,$clientEp),$after.Replace($sqlEp,('1'*64)),$after.Replace('172.18.0.2/24','172.18.0.8/24'),$before,($after+"`n"+('9'*64)+'|'+('8'*64)+'|172.18.0.5/24'))){
 $denied=$false;try{$null=Probe $before $bad}catch{$denied=$true};Check $denied 'foreign/changed/duplicate/invalid endpoint rejected'
}
$denied=$false;try{$null=Probe ($before+"`n"+('9'*64)+'|'+('8'*64)+'|172.18.0.5/24') $after}catch{$denied=$true};Check $denied 'unexpected initial membership rejected'
$markers=[Collections.Generic.List[string]]::new()
$markers.Add('PVH_EF_IDENTITY_OK')
for($i=1;$i -le 60;$i++){ $n=$i.ToString('000');$markers.Add("PVH_API_MIGRATION_${n}_BEGIN");$markers.Add("PVH_API_MIGRATION_${n}_END") }
$markers.Add('PVH_EF_MIGRATIONS_OK|60|PENDING_1')
$receipt=Get-PvhEfFixtureReceipt 0 ($markers -join "`n")
Check ($receipt.Valid -and $receipt.Success -and $receipt.IdentityVerified -and $receipt.Progress.LastCompleted -eq 60) 'actual EF success receipt'
$currentText=($markers -join "`n").Replace('PENDING_1','PENDING_2')
$r=Get-PvhEfFixtureReceipt 0 $currentText -ExpectedPending 2
Check ($r.Valid -and $r.Success -and $r.Progress.LastCompleted -eq 60) 'current catalog receipt with explicit two pending'
$r=Get-PvhEfFixtureReceipt 0 $currentText
Check (!$r.Valid -and !$r.Success) 'historical pin does not accept new receipt implicitly'
$r=Get-PvhEfFixtureReceipt 0 ($markers -join "`n") -ExpectedPending 2
Check (!$r.Valid -and !$r.Success) 'current catalog rejects historical receipt'
$prefix=($markers[0..5]) -join "`n"
$r=Get-PvhEfFixtureReceipt 2 ($prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_MULTIPLE_KNOWN|207,1750|false")
Check ($r.Valid -and !$r.Success -and $r.Progress.LastCompleted -eq 2 -and $r.Progress.ActiveIndex -eq 3 -and $r.Failure.KnownNumbers.Count -eq 2) 'specific migration failure receipt'
$r=Get-PvhEfFixtureReceipt 2 ($prefix+"`nPVH_EF_BLOCKED|AFTER|3|SQL_OTHER|207|true")
Check ($r.Valid -and $r.Failure.Unknown -and $r.Failure.KnownNumbers[0] -eq 207) 'unknown error number suppressed'
$r=Get-PvhEfFixtureReceipt 2 ("PVH_EF_BLOCKED|INPUT|0|FIXTURE_PASSWORD|none|false")
Check ($r.Valid -and !$r.IdentityVerified -and $r.Failure.Ordinal -eq 0) 'early input failure fixed receipt'
$r=Get-PvhEfFixtureReceipt 2 ('PVH_EF_IDENTITY_OK'+"`nPVH_EF_BLOCKED|CATALOG|0|MIGRATION_CATALOG|none|false")
Check ($r.Valid -and $r.IdentityVerified -and !$r.Success) 'catalog failure after identity marker'
$r=Get-PvhEfFixtureReceipt 2 (($markers[0..4] -join "`n")+"`nPVH_EF_BLOCKED|BEFORE|3|MIGRATION_PREFIX|none|false")
Check ($r.Valid -and $r.Progress.LastCompleted -eq 2 -and $null -eq $r.Progress.ActiveIndex) 'before migration marker consistency'
foreach($bad in @($prefix+"`nPVH_EF_BLOCKED|MIGRATE|4|SQL_SCHEMA_OBJECT|207|false",$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_SCHEMA_OBJECT|99999|false",$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_SCHEMA_OBJECT|207|true",$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|RAW_PRIVATE|none|false",$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_MULTIPLE_KNOWN|1750,207|false",$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_MULTIPLE_KNOWN|207,207|false",$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_MULTIPLE_KNOWN|207|false",$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_SCHEMA_OBJECT|207|false`nPVH_EF_BLOCKED|MIGRATE|3|SQL_SCHEMA_OBJECT|207|false",($markers -join "`n"),('A'*32769))){
 $r=Get-PvhEfFixtureReceipt 2 $bad;Check (!$r.Valid -and !$r.Success -and $null -eq $r.Failure) 'malformed/conflicting helper receipt denied'
}
$r=Get-PvhEfFixtureReceipt 0 ($markers[0..119] -join "`n")
Check (!$r.Valid -and !$r.Success) 'zero exit missing final marker denied'
$r=Get-PvhEfFixtureReceipt 2 ("SECRET_RAW`n"+$prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_SCHEMA_OBJECT|207|false")
Check ($r.Valid -and (($r|ConvertTo-Json -Depth 8) -notmatch 'SECRET_RAW')) 'raw output not returned'
Check ($src.Contains('633ECF46E90216F10E0D2FF84D4F897B4CEE548A81CFC92ACFD8E1ACA14D631E')) 'helper publish context pinned'
Check ($src.Contains('7931555143B9F965CA60FADEA17925BB86869AEC1FCCA5EF35570C6404773335')) 'helper assembly pinned'
Check ($src.Contains('GRANT VIEW SERVER PERFORMANCE STATE TO')) 'dedicated fixture session DMV privilege'
foreach($role in @('db_ddladmin','db_datareader','db_datawriter')){Check ($src.Contains("ALTER ROLE $role ADD MEMBER ["+'$migrationLogin'+']')) 'dedicated exact DB role'}
Check (!$src.Contains('ALTER ROLE db_owner ADD MEMBER')) 'no db_owner role'
Check ($src.Contains("REVOKE VIEW SERVER PERFORMANCE STATE FROM")) 'synthetic login privilege cleanup'
Check ($src.Contains("'/fixture/PvhApiTlsMigrationFixture.dll','--run-synthetic') '' 780")) 'bounded exact helper exec'
Check ($src.Contains('Get-FileHash -LiteralPath $schemaPath')) 'original EF evidence pin remains'
Check (!$src.Contains('/tmp/pvh-api-session.sql,/tmp/pvh-api-fixture-schema-orchestrated.sql')) 'no flattened migration execution'
Check ($src.Contains('Get-PvhEfFixtureHelperEndpoint')) 'helper network proof'
Check ($src.Contains('pvh-api-migrator-input.json')) 'private file-only input'
Check ($src.Contains('TrustServerCertificate=False')) 'original read-only API TLS unchanged'
$tokens=$null;$errors=$null;$aAst=[Management.Automation.Language.Parser]::ParseFile($old,[ref]$tokens,[ref]$errors);Check ($errors.Count -eq 0) 'old AST'
$tokens=$null;$errors=$null;$bAst=[Management.Automation.Language.Parser]::ParseFile($new,[ref]$tokens,[ref]$errors);Check ($errors.Count -eq 0) 'new AST'
foreach($name in @('Resource-Sample','Assert-Idle','Guard','Assert-Network','Assert-Volume','Assert-Container','Assert-OwnedEffects','Read-EndpointBinding','Assert-EndpointBinding','Assert-Effects','Assert-PrivateDir','Assert-PrivateFile','Sql','Require-Sql','Require-ApiSql','Read-ApiFingerprint','Assert-ApiContainer','HttpStatus')){
 $predicate={param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name}
 $x=@($aAst.FindAll($predicate,$true));$y=@($bAst.FindAll($predicate,$true))
 Check ($x.Count -eq 1 -and $y.Count -eq 1 -and $x[0].Extent.Text -ceq $y[0].Extent.Text) "unchanged $name"
}

# V2 fixed diagnostics: every permitted ordinal, stage scope, and value suppression.
foreach($kind in @('TYPE','NULL','VALUE')){
 for($i=0;$i -lt 35;$i++){
  $cat='SQL_IDENTITY_'+$kind+'_'+$i.ToString('D2',[Globalization.CultureInfo]::InvariantCulture)
  $r=Get-PvhEfFixtureReceipt 2 "PVH_EF_BLOCKED|SQL_IDENTITY|0|$cat|none|false"
  Check ($r.Valid -and !$r.IdentityVerified -and $r.Failure.Category -ceq $cat) 'fixed ordinal'
 }
}
foreach($cat in @('SQL_SET_SESSION_RUNTIME','SQL_IDENTITY_CONNECTION_RUNTIME','SQL_IDENTITY_EXEC_RUNTIME','SQL_IDENTITY_ROW_RUNTIME','SQL_IDENTITY_METADATA_RUNTIME','SQL_IDENTITY_VALUE_RUNTIME','SQL_IDENTITY_DISPOSAL_RUNTIME','SQL_IDENTITY_SHAPE','SQL_IDENTITY_ROW')){
 $r=Get-PvhEfFixtureReceipt 2 "PVH_EF_BLOCKED|SQL_IDENTITY|0|$cat|none|false"
 Check ($r.Valid -and $r.Failure.Category -ceq $cat) 'fixed phase'
}
foreach($bad in @('SQL_IDENTITY_TYPE_35','SQL_IDENTITY_NULL_99','SQL_IDENTITY_TYPE_1','SQL_IDENTITY_TYPE_001','SQL_IDENTITY_RAW_01','SQL_IDENTITY_TYPE_01_X','SQL_IDENTITY_VALUE_35')){
 Check (!(Get-PvhEfFixtureReceipt 2 "PVH_EF_BLOCKED|SQL_IDENTITY|0|$bad|none|false").Valid) 'out of range or unknown category denied'
}
foreach($bad in @('PVH_EF_BLOCKED|INPUT|0|SQL_IDENTITY_TYPE_01|none|false','PVH_EF_BLOCKED|TLS_CONNECT|0|SQL_SET_SESSION_RUNTIME|none|false',($prefix+"`nPVH_EF_BLOCKED|MIGRATE|3|SQL_IDENTITY_TYPE_01|none|false"),($prefix+"`nPVH_EF_BLOCKED|AFTER|3|SQL_SET_SESSION_RUNTIME|none|false"),'PVH_EF_BLOCKED|SQL_IDENTITY|0|SQL_IDENTITY_TYPE_01|207|false')){
 Check (!(Get-PvhEfFixtureReceipt 2 $bad).Valid) 'new diagnostic outside identity phase denied'
}
$r=Get-PvhEfFixtureReceipt 2 ($prefix+"`nPVH_EF_BLOCKED|AFTER|3|SQL_IDENTITY_TYPE_01|none|false")
Check ($r.Valid -and $r.IdentityVerified -and $r.Failure.Ordinal -eq 3) 'identity check after actual migration'

Write-Host "PURE_EF_RUNNER_GUARDS_PASSED $checks"
