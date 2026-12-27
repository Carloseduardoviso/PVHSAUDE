param([Parameter(Mandatory)][ValidatePattern('^sha256:[a-f0-9]{64}$')][string]$BaseImageId)
$ErrorActionPreference='Stop'
$w='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Worktrees\PVH-TLS-Api-Run-aa7fcb6'
$p=Join-Path $w 'scripts\Invoke-PvhApiTlsCandidateFixture.EfRuntimeIdentityV2.ps1'
$module=Join-Path $w 'scripts\PvhSqlBackupRestoreFixture.Guards.psm1'
$schema='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Api-Build-aa7fcb6\fixture-schema.sql'
$schemaSha='C87D61CFADCC3D7817ED99E47039EFE0715287C5CFA10DCE25EED0E839D5B146'
$batch=Join-Path $w 'scripts\PvhApiTlsCandidateFixture.MigrationBatches.psm1';if((Get-FileHash $batch).Hash -cne '7D680846C94AFD821899057463B444202596C7ECEF2E208636874B19493754B4'){throw 'BATCH_PIN'}
$pure=Join-Path $w 'scripts\Test-PvhApiMigrationBatchOrchestration.ps1';if((Get-FileHash $pure).Hash -cne '3D262A48B49E4E81BDCD739E9D93202BB1FAFCADC9D98343EB65A8EE3C20DC1A'){throw 'PURE_PIN'}
$efGuard=Join-Path $w 'scripts\PvhApiTlsCandidateFixture.EfRuntimeIdentityV2Guards.psm1';if((Get-FileHash $efGuard).Hash -cne '5D619CA79A4D63DFC5780845096FEEBE98AAC9C8F195EADFCEDD7D429577FBFE'){throw 'EF_GUARD_PIN'}
$efPure=Join-Path $w 'scripts\Test-PvhEfRuntimeFixture.IdentityV2Guards.ps1';if((Get-FileHash $efPure).Hash -cne '72DBB7A1E955DD632807AB69129C24B48410B653576139D1C3AAA0A1B87ACF7A'){throw 'EF_PURE_PIN'}
$diag=Join-Path $w 'scripts\PvhApiTlsCandidateFixture.Diagnostics.psm1';if((Get-FileHash $diag).Hash -cne '21A55A0F6613CCF86EEF4CDDF14FB3511B61B3DFD0663C8B9DF9FCFAABEB6204'){throw 'DIAG_PIN'}
if((Get-FileHash $p).Hash -cne '15C60EAF32414883A4CE6ABF826B47D0B08F1546AFBADF05AAC16FF7BB9BD62B' -or (Get-FileHash $module).Hash -cne '04562A4FF1EA22D202ADD84A7FF2C5A3174DA47A1AB3216CF558BFC50B53A429' -or (Get-FileHash $schema).Hash -cne $schemaSha){throw 'PIN_CHANGED'}
if($env:DOCKER_HOST -or $env:DOCKER_CONTEXT -or (docker context show) -cne 'desktop-linux'){throw 'CONTEXT'}
$privateRoot='C:\Users\Carlos Eduardo\AppData\Local'
function Read-Residual {
 $c=@(docker --context desktop-linux ps -aq --filter label=pvh.sql.fixture|Where-Object {$_}).Count;if($LASTEXITCODE -ne 0){throw 'DOCKER_PS'}
 $n=@(docker --context desktop-linux network ls -q --filter label=pvh.sql.fixture|Where-Object {$_}).Count;if($LASTEXITCODE -ne 0){throw 'DOCKER_NETWORK'}
 $v=@(docker --context desktop-linux volume ls -q --filter label=pvh.sql.fixture|Where-Object {$_}).Count;if($LASTEXITCODE -ne 0){throw 'DOCKER_VOLUME'}
 $d=@(Get-ChildItem -LiteralPath $privateRoot -Directory -Filter 'PVH-SqlFixture-*' -Force).Count
 $i=@(docker --context desktop-linux image ls -a -q --filter label=pvh.sql.fixture|Where-Object {$_}|Sort-Object -Unique).Count;if($LASTEXITCODE -ne 0){throw 'DOCKER_IMAGE'}
 return "$c/$n/$v/$d/$i"
}
$before=Read-Residual;Write-Host "RESIDUAL_BEFORE=$before";if($before -cne '0/0/0/0/0'){throw 'RESIDUAL'}
$tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($p,[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'AST_ERRORS'}
foreach($name in @('Resource-Sample','Assert-Idle')){
 $f=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name},$true))
 if($f.Count -ne 1){throw 'GUARD_AST'}
 . ([ScriptBlock]::Create($f[0].Extent.Text))
}
$a=Resource-Sample;Start-Sleep 8;$b=Resource-Sample;Assert-Idle $a $b;Start-Sleep 8;$c=Resource-Sample;Assert-Idle $b $c
Write-Host "BASELINE_OK cpu=$($a.Cpu)/$($b.Cpu)/$($c.Cpu) freeKiB=$($a.Free)/$($b.Free)/$($c.Free) ACTION=0 idle=$($c.Workers.Count)"
& $p -RunSynthetic -AcceptSqlDeveloperFixtureLicense -SqlImageId 'sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f' -BaseApiImageId $BaseImageId -BaseApiImageTag 'pvh-tls-api-base:aa7fcb6' -ExpectedSchemaSha256 $schemaSha
$status=$LASTEXITCODE
$after=Read-Residual;Write-Host "RESIDUAL_AFTER=$after EXIT=$status"
if($status -ne 0 -or $after -cne '0/0/0/0/0'){exit 2}
exit 0