$ErrorActionPreference='Stop'
$w='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Worktrees\PVH-TLS-Api-Run-aa7fcb6'
$proj=Join-Path $w 'tests\PvhApiTlsMigrationFixtureIdentityV2\PvhApiTlsMigrationFixture.csproj'
$root='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-EF-MigrationHelperIdentityV2-aa7fcb6'
$fixture=Split-Path -Parent $proj
if((git -C $w rev-parse HEAD).Trim() -cne 'aa7fcb6bfac3538f563e4ceeab94682e37834fd4'){throw 'BASE_CHANGED'}
git -C $w diff --quiet HEAD --;if($LASTEXITCODE -ne 0){throw 'TRACKED_SOURCE_CHANGED'}
if((Get-FileHash $proj).Hash -cne '83E081D081D3B14C178F007CBD58792807880CA271D2D091E40160FBD2DD2C5E' -or
   (Get-FileHash (Join-Path $fixture 'Program.cs')).Hash -cne '3B51AADDBF5E3B76191829BD899FDECDF98BA2E67CB6DA3F0DA978E7E530C112' -or
   (Get-FileHash (Join-Path $fixture 'SelfTest.cs')).Hash -cne 'B7924B2DC2E0CB3A0E9284C5489A258D091F42BA653AC30AEDF19C10EB6ED95C'){throw 'HELPER_PIN'}
if(Test-Path -LiteralPath $root){throw 'OUTPUT_EXISTS'}
$privateRoot='C:\Users\Carlos Eduardo\AppData\Local'
$runner=Join-Path $w 'scripts\Invoke-PvhApiTlsCandidateFixture.MigrationBatches.ps1'
if((Get-FileHash $runner).Hash -cne '419A64A2F0502947F21CA7061621696A4E078EB6804ABD255E652B612FF46AE4'){throw 'GUARD_PIN'}
$t=$null;$e=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($runner,[ref]$t,[ref]$e);if($e.Count){throw 'AST'}
foreach($name in @('Resource-Sample','Assert-Idle')){$f=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name},$true));if($f.Count -ne 1){throw 'GUARD_AST'};. ([ScriptBlock]::Create($f[0].Extent.Text))}
$a=Resource-Sample;Start-Sleep 8;$b=Resource-Sample;Assert-Idle $a $b;Start-Sleep 8;$c=Resource-Sample;Assert-Idle $b $c
Write-Host "BASELINE_OK cpu=$($a.Cpu)/$($b.Cpu)/$($c.Cpu) freeKiB=$($a.Free)/$($b.Free)/$($c.Free) ACTION=0 idle=$($c.Workers.Count)"
$null=New-Item -ItemType Directory -Path $root
$cache='C:\Users\Carlos Eduardo\.nuget\packages'
$shared='C:\Program Files (x86)\Microsoft Visual Studio\Shared\NuGetPackages'
$nuget="$root\NuGet.Config"
[IO.File]::WriteAllText($nuget,'<?xml version="1.0" encoding="utf-8"?><configuration><packageSources><clear/><add key="local" value="'+$cache+'"/><add key="shared" value="'+$shared+'"/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders><config><add key="globalPackagesFolder" value="'+$cache+'"/></config></configuration>')
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1';$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
Set-Location $w
$dotnet='C:\Program Files\dotnet\dotnet.exe'
& $dotnet restore $proj --configfile $nuget --source $cache --source $shared --disable-parallel -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=false -m:1 /p:UseSharedCompilation=false > "$root\restore.log" 2>&1
if($LASTEXITCODE -ne 0){Write-Host ('RESTORE_FAILED '+((Get-Content "$root\restore.log"|ForEach-Object {if($_ -match 'error ([A-Z]+\d+)'){$Matches[1]}}|Sort-Object -Unique)-join ','));exit 2}
Write-Host 'RESTORE_OFFLINE_OK'
$publish="$root\publish"
& $dotnet publish $proj -c Release --no-restore --no-self-contained -p:UseAppHost=false -p:UseSharedCompilation=false -m:1 -o $publish > "$root\publish.log" 2>&1
if($LASTEXITCODE -ne 0){Write-Host ('PUBLISH_FAILED '+((Get-Content "$root\publish.log"|ForEach-Object {if($_ -match 'error ([A-Z]+\d+)'){$Matches[1]}}|Sort-Object -Unique)-join ','));exit 2}
Write-Host 'PUBLISH_OK'
$required=@{
 'PVHSAUDE.Infra.Data.dll'='73D197A6CDC133433284EEB86B6A9833F8DEEF5D2C6AC0770E25012EE1A3E187'
 'Microsoft.EntityFrameworkCore.dll'='9CF183ABFFC9D6920E8366B75AF8388BC502FEBAAA0E3D9FE41A4906A68D3065'
 'Microsoft.EntityFrameworkCore.SqlServer.dll'='6E7CBCA634981DD72696EF3C4EBAB9F3C1A4F27919B14772E80179DBFFA8AB5A'
 'Microsoft.Data.SqlClient.dll'='EA23109D4D4ECFD1CBCE54F04630A98201C6E565F989F3A3556D25552139AB96'
}
foreach($name in $required.Keys){
 $f=Join-Path $publish $name
 if(!(Test-Path -LiteralPath $f -PathType Leaf) -or (Get-FileHash -LiteralPath $f).Hash -cne $required[$name]){throw 'EXISTING_ASSEMBLY_PIN_MISMATCH'}
}
$entries=@(Get-ChildItem -LiteralPath $publish -Recurse -Force)
if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'PUBLISH_REPARSE'}
$files=@($entries|Where-Object {!$_.PSIsContainer})
foreach($file in $files){
 $rel=[IO.Path]::GetRelativePath($publish,$file.FullName).Replace('\','/')
 if($rel -cnotmatch '^[A-Za-z0-9_.+/-]+$' -or $file.Extension.ToLowerInvariant() -cnotin @('.dll','.pdb','.json','.so','.dylib') -or
    ($file.Extension -ieq '.json' -and $rel -cnotin @('PvhApiTlsMigrationFixture.deps.json','PvhApiTlsMigrationFixture.runtimeconfig.json')) -or
    $file.Name -match '(?i)appsettings|secret|credential|\.env'){throw 'PUBLISH_CONTENT_DENIED'}
}
foreach($name in @('PvhApiTlsMigrationFixture.dll','PvhApiTlsMigrationFixture.deps.json','PvhApiTlsMigrationFixture.runtimeconfig.json')){if(!(Test-Path -LiteralPath (Join-Path $publish $name) -PathType Leaf)){throw 'HELPER_OUTPUT_MISSING'}}
$records=@($files|ForEach-Object{[IO.Path]::GetRelativePath($publish,$_.FullName).Replace('\','/')+'|'+$_.Length+'|'+(Get-FileHash -LiteralPath $_.FullName).Hash});[Array]::Sort($records,[StringComparer]::Ordinal)
$digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($records -join "`n")))
$result=& $dotnet (Join-Path $publish 'PvhApiTlsMigrationFixture.dll') --self-test 2>&1
if($LASTEXITCODE -ne 0 -or @($result).Count -ne 1 -or [string]$result -cnotmatch '^PVH_EF_PURE_PASS\|([1-9][0-9]{1,3})$' -or [int]$Matches[1] -lt 70){Write-Host 'SELFTEST_FAILED';exit 2}
Write-Host $result
Write-Host "HELPER_PUBLISH_MANIFEST files=$($records.Count) sha=$digest helper=$((Get-FileHash (Join-Path $publish 'PvhApiTlsMigrationFixture.dll')).Hash) deps=$((Get-FileHash (Join-Path $publish 'PvhApiTlsMigrationFixture.deps.json')).Hash) runtime=$((Get-FileHash (Join-Path $publish 'PvhApiTlsMigrationFixture.runtimeconfig.json')).Hash) EXISTING_ASSEMBLIES_EXACT=true"
