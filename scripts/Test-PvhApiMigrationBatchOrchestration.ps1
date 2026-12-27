param([switch]$Legacy)
$ErrorActionPreference='Stop'
$dir=$PSScriptRoot
$old=Join-Path $dir 'Invoke-PvhApiTlsCandidateFixture.SchemaSession.ps1'
$new=Join-Path $dir 'Invoke-PvhApiTlsCandidateFixture.MigrationBatches.ps1'
$runner=[IO.File]::ReadAllText($(if($Legacy){$old}else{$new}))
$checks=0
function Check([bool]$Condition,[string]$Name){if(!$Condition){throw "FAIL: $Name"};$script:checks++}
Check ($runner.Contains('New-PvhApiMigrationBatchScript')) 'synthetic EF script must separate known DDL/DML command boundaries'
Import-Module (Join-Path $dir 'PvhApiTlsCandidateFixture.MigrationBatches.psm1') -Force
$schema='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Api-Build-aa7fcb6\fixture-schema.sql'
$bytes=[IO.File]::ReadAllBytes($schema)
$pin='C87D61CFADCC3D7817ED99E47039EFE0715287C5CFA10DCE25EED0E839D5B146'
Check ((Get-FileHash $schema).Hash -ceq $pin) 'original exact schema pin'
$a=New-PvhApiMigrationBatchScript $bytes
$b=New-PvhApiMigrationBatchScript $bytes
Check ($a.OriginalSha256 -ceq $pin -and $a.DerivedSha256 -ceq $b.DerivedSha256 -and $a.OriginalReconstructionVerified) 'deterministic byte-reversible insertion-only transform'
Check ($a.MigrationCount -eq 60 -and $a.BoundaryCount -eq 6 -and $a.MarkerCount -eq 120) 'exact sixty migrations, six batch boundaries, 120 markers'
Check ((Get-FileHash $schema).Hash -ceq $pin) 'original on disk untouched'
Check ($a.Bytes[0] -eq 239 -and $a.Bytes[1] -eq 187 -and $a.Bytes[2] -eq 191) 'UTF8 BOM retained'
$t=[Text.UTF8Encoding]::new($false,$true).GetString($a.Bytes,3,$a.Bytes.Length-3)
foreach($boundary in @('UPDATE [Beneficiario] SET [NovoId] = NEWID();','DECLARE @var4 nvarchar(max);','UPDATE [Usuario] SET [MenusPermitidos]','UPDATE [Beneficiario] SET [Codigo]','WITH Maximo AS (SELECT ISNULL(MAX(TRY_CONVERT(int, SUBSTRING([Codigo]','UPDATE dbo.AsaasCobrancaVinculo')){
 Check ($t -cmatch ("(?m)^GO\r?\n"+[regex]::Escape($boundary))) "known boundary separated"
}
Check ([regex]::Matches($t,'(?m)^BEGIN TRANSACTION;\s*$').Count -eq 60) 'no new transactions'
Check ([regex]::Matches($t,'(?m)^COMMIT;\s*$').Count -eq 60) 'no new commits'
Check ([regex]::Matches($t,'(?m)^INSERT INTO \[__EFMigrationsHistory\]').Count -eq 60) 'no extra history rows'
Check ($t -cnotmatch '20261226233733_AsaasProductionPersistenciaSegregada') 'final migration remains pending'
Check ([regex]::Matches($t,"SELECT 'PVH_API_MIGRATION_[0-9]{3}_(?:BEGIN|END)';").Count -eq 120) 'fixed progress markers'
Check ([regex]::Matches($t,'(?m)^GO\r?\n').Count -eq 187) 'exact six new boundaries plus 120 marker batches'
$parts=[regex]::Split($t,'(?m)^GO\r?\n');$beginCount=0;$endCount=0
for($part=0;$part -lt $parts.Count;$part++){
 if($parts[$part] -cmatch "SELECT 'PVH_API_MIGRATION_[0-9]{3}_BEGIN';"){
  Check ($part+1 -lt $parts.Count -and $parts[$part+1].TrimStart().StartsWith('BEGIN TRANSACTION;',[StringComparison]::Ordinal)) 'begin marker precedes original transaction'
  $beginCount++
 }
 if($parts[$part] -cmatch "SELECT 'PVH_API_MIGRATION_[0-9]{3}_END';"){
  Check ($part -gt 0 -and $parts[$part-1].TrimEnd().EndsWith('COMMIT;',[StringComparison]::Ordinal)) 'end marker only after original commit'
  $endCount++
 }
}
Check ($beginCount -eq 60 -and $endCount -eq 60) 'all marker positions validated'

Check ([regex]::Matches($t,"(?m)^IF @@TRANCOUNT<>0").Count -eq 120) 'transaction count explicitly checked before/after every migration'
$mut=[byte[]]$bytes.Clone();$mut[100]=$mut[100] -bxor 1;$denied=$false;try{$null=New-PvhApiMigrationBatchScript $mut}catch{$denied=$true};Check $denied 'mutated original input denied'
$originalText=[Text.UTF8Encoding]::new($false,$true).GetString($bytes,3,$bytes.Length-3)
foreach($changed in @($originalText.Replace('20260908195654_IdentificadoresGuid','20260908174441_CreateBeneficiarios'),$originalText.Replace('20260908195654_IdentificadoresGuid',''),($originalText+"GO`n"))){
 $input=[byte[]](@(239,187,191)+[Text.UTF8Encoding]::new($false,$true).GetBytes($changed))
 $denied=$false;try{$null=New-PvhApiMigrationBatchScript $input}catch{$denied=$true}
 Check $denied 'duplicate/missing migration ID or extra GO input denied'
}

$lines=[Collections.Generic.List[string]]::new();for($i=1;$i -le 60;$i++){ $n=$i.ToString('000');$lines.Add("PVH_API_MIGRATION_${n}_BEGIN");$lines.Add("PVH_API_MIGRATION_${n}_END") }
$r=Get-PvhApiMigrationProgress ($lines -join "`n")
Check ($r.Valid -and $r.LastCompleted -eq 60 -and $null -eq $r.ActiveIndex -and $r.Complete) 'all progress markers complete'
$r=Get-PvhApiMigrationProgress (($lines[0..4]) -join "`n")
Check ($r.Valid -and $r.LastCompleted -eq 2 -and $r.ActiveIndex -eq 3 -and !$r.Complete) 'exact failing migration prefix'
$r=Get-PvhApiMigrationProgress ''
Check ($r.Valid -and $r.LastCompleted -eq 0 -and $null -eq $r.ActiveIndex -and !$r.Complete) 'failure before first migration'
foreach($bad in @("PVH_API_MIGRATION_001_END","PVH_API_MIGRATION_002_BEGIN","PVH_API_MIGRATION_001_BEGIN`nPVH_API_MIGRATION_001_BEGIN","PVH_API_MIGRATION_001_BEGIN`nPVH_API_MIGRATION_002_END","PVH_API_MIGRATION_061_BEGIN","PVH_API_MIGRATION_XYZ_BEGIN","prefix PVH_API_MIGRATION_001_BEGIN","PVH_API_MIGRATION_001_BEGIN suffix",('A'*65537))){
 $r=Get-PvhApiMigrationProgress $bad;Check (!$r.Valid -and !$r.Complete -and $null -eq $r.ActiveIndex -and $r.LastCompleted -eq 0) 'invalid or ambiguous progress denied'
}
$plain=Get-PvhApiMigrationProgress "PRIVATE_RAW`nPVH_API_MIGRATION_001_BEGIN`nPRIVATE_RAW"
Check ($plain.Valid -and $plain.ActiveIndex -eq 1 -and (($plain|ConvertTo-Json -Compress) -notmatch 'PRIVATE_RAW')) 'diagnostic never leaks raw'
Check ($runner.Contains('Get-FileHash -LiteralPath $schemaPath')) 'original input remains pinned'
Check ($runner.Contains('Get-PvhApiMigrationProgress')) 'runtime requires progress proof'
Check ($runner.Contains('/tmp/pvh-api-session.sql,/tmp/pvh-api-fixture-schema-orchestrated.sql')) 'same sqlcmd session applies derived script'
Check ($runner.Contains("'-I','-f','i:65001,o:65001','-x'")) 'session flags unchanged'
Check ($runner.Contains('TrustServerCertificate=False')) 'API TLS unchanged'
Check ($runner.Contains('db_datareader ADD MEMBER')) 'least privilege unchanged'
$tokens=$null;$errors=$null;$aAst=[Management.Automation.Language.Parser]::ParseFile($old,[ref]$tokens,[ref]$errors);Check ($errors.Count -eq 0) 'prior runner AST'
$tokens=$null;$errors=$null;$bAst=[Management.Automation.Language.Parser]::ParseFile($new,[ref]$tokens,[ref]$errors);Check ($errors.Count -eq 0) 'new runner AST'
foreach($name in @('Resource-Sample','Assert-Idle','Guard','Assert-Network','Assert-Volume','Assert-Container','Assert-OwnedEffects','Read-EndpointBinding','Assert-EndpointBinding','Assert-Effects','Assert-PrivateDir','Assert-PrivateFile','Sql','Require-Sql','Require-ApiSql','Read-ApiFingerprint','Assert-ApiContainer','HttpStatus')){
 $predicate={param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name}
 $x=@($aAst.FindAll($predicate,$true));$y=@($bAst.FindAll($predicate,$true))
 Check ($x.Count -eq 1 -and $y.Count -eq 1 -and $x[0].Extent.Text -ceq $y[0].Extent.Text) "unchanged $name"
}
Write-Host "PURE_BATCH_GUARDS_PASSED $checks DERIVED_SHA=$($a.DerivedSha256)"
