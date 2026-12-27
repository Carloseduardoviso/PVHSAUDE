$ErrorActionPreference='Stop'
$w='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Worktrees\PVH-TLS-Api-Run-aa7fcb6'
$root='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Api-Build-aa7fcb6'
if((git -C $w rev-parse HEAD).Trim() -cne 'aa7fcb6bfac3538f563e4ceeab94682e37834fd4'){throw 'BASE_CHANGED'}
if(Test-Path $root){throw 'OUTPUT_EXISTS'}
if((docker context show) -cne 'desktop-linux'){throw 'CONTEXT'}
$prev=$null
foreach($i in 1..3){
  $cpu=(Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'").PercentProcessorTime
  $mem=(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory
  $actions=@(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.Name -match '^(dotnet|msbuild|testhost|vstest.console|java|node|python|pwsh|powershell|cmd)(\.exe)?$' -and $_.CommandLine -match '(?i)(?:^|\s)(?:build|test|restore|publish|--test|--runInBand)(?:\s|$)|testhost|vstest|gradle|jest|vitest|tsc\.js|vite\.js|npm-cli\.js|pnpm\.cjs|graphify'}).Count
  Write-Host "GUARD $i CPU=$cpu FREE=$mem ACTION=$actions"
  if($cpu -ge 80 -or $mem -lt 8388608 -or $actions -gt 0 -or (Get-PSDrive C).Free -lt 10GB -or @(Get-ScheduledTask -TaskName 'RAC-SQL-Backup-*' | Where-Object State -eq Running).Count){throw 'RESOURCE_GUARD'}
  if($i -lt 3){Start-Sleep -Seconds 8}
}
$null=New-Item -ItemType Directory -Path $root
$null=New-Item -ItemType Directory -Path "$root\context"
$cache='C:\Users\Carlos Eduardo\.nuget\packages'
$shared='C:\Program Files (x86)\Microsoft Visual Studio\Shared\NuGetPackages'
$nuget="$root\NuGet.Config"
[IO.File]::WriteAllText($nuget,'<?xml version="1.0" encoding="utf-8"?><configuration><packageSources><clear/><add key="local" value="'+$cache+'"/><add key="shared" value="'+$shared+'"/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders><config><add key="globalPackagesFolder" value="'+$cache+'"/></config></configuration>')
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1';$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1';$env:ASPNETCORE_ENVIRONMENT='Production';$env:DOTNET_ENVIRONMENT='Production'
$env:ConnectionStrings__DefaultConnection='Server=tcp:127.0.0.1,1;Database=PVH_OFFLINE_SCRIPT_ONLY;User ID=none;Password=not-real;Encrypt=True;TrustServerCertificate=False;Connect Timeout=1'
$env:Asaas__Environment='Production';$env:Asaas__Enabled='false';$env:Asaas__Production__RuntimeEnabled='false';$env:Database__AutoMigrateOnStartup='false';$env:Asaas__AllowAutomaticMigrations='false';$env:Email__Enabled='false';$env:Jwt__SecretKey='SyntheticFixtureKeyNeverForRealUse0123456789';$env:Jwt__Issuer='fixture';$env:Jwt__Audience='fixture'
Set-Location $w
$proj='src/Api/PVHSAUDE.Api.csproj'
& 'C:\Program Files\dotnet\dotnet.exe' restore $proj --configfile $nuget --source $cache --source $shared --disable-parallel -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=false -m:1 /p:UseSharedCompilation=false > "$root\restore.log" 2>&1
if($LASTEXITCODE -ne 0){Write-Host ('RESTORE_FAILED ' + ((Get-Content "$root\restore.log" | Select-String '^.+error [A-Z]+\d+' | ForEach-Object {if($_ -match 'error ([A-Z]+\d+)'){$Matches[1]}}|Sort-Object -Unique)-join ','));exit 2}
Write-Host 'RESTORE_OFFLINE_OK'
& 'C:\Program Files\dotnet\dotnet.exe' publish $proj -c Release --no-restore --no-self-contained -p:UseAppHost=false -p:UseSharedCompilation=false -m:1 -o "$root\context\app" > "$root\publish.log" 2>&1
if($LASTEXITCODE -ne 0){Write-Host ('PUBLISH_FAILED ' + ((Get-Content "$root\publish.log" | Select-String 'error [A-Z]+\d+' | ForEach-Object {if($_ -match 'error ([A-Z]+\d+)'){$Matches[1]}} |Sort-Object -Unique)-join ','));exit 2}
Write-Host 'PUBLISH_OK'
$schema="$root\fixture-schema.sql"
$ef='C:\Users\Carlos Eduardo\.dotnet\tools\dotnet-ef.exe'
$guid='PVHSAUDE_AsaasProductionTeste_'+[guid]::NewGuid().ToString('N')
& $ef migrations script 0 20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas --project src/Infra/Infra.Data --startup-project src/Api --configuration Release --no-build --output $schema -- --asaas-production-schema-ensaio $guid > "$root\ef-script.log" 2>&1
if($LASTEXITCODE -ne 0 -or !(Test-Path $schema -PathType Leaf)){Write-Host 'EF_SCRIPT_FAILED';exit 2}
$schemaText=[IO.File]::ReadAllText($schema)
if($schemaText -match '20261226233733_AsaasProductionPersistenciaSegregada' -or $schemaText -notmatch '20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas'){throw 'EF_SCRIPT_RANGE'}
Write-Host "SCHEMA_SQL_OK bytes=$((Get-Item $schema).Length) sha=$((Get-FileHash $schema).Hash)"
# Only synthetic app configuration in image context. No real config or keys copied.
$dest="$root\context\app"
if((Get-Item -LiteralPath $dest).FullName -cne $dest){throw 'PUBLISH_PATH'}
foreach($f in @(Get-ChildItem -LiteralPath $dest -File -Filter 'appsettings*.json')){
 if($f.Name -notin @('appsettings.json','appsettings.Development.json')){throw 'UNEXPECTED_CONFIG'}
 Remove-Item -LiteralPath $f.FullName -Force
}
[IO.File]::WriteAllText("$dest\appsettings.json",'{}')
$unsafe=@(Get-ChildItem -LiteralPath $dest -Recurse -File | Where-Object {$_.Name -match '(?i)^\.env(?:\.|$)|\.(pfx|pem|key|bak|db|sqlite|log)$|^appsettings\.(?!json$).+'})
if($unsafe.Count -gt 0){throw 'UNSAFE_ARTIFACT_PRESENT'}
$dockerFile=@'
FROM mcr.microsoft.com/dotnet/aspnet@sha256:3ffdf0657148df352d2154424a051dc1db6be4ace53f55399a683ca78d44d2d6
WORKDIR /app
COPY app/ .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet","PVHSAUDE.Api.dll"]
'@
[IO.File]::WriteAllText("$root\context\Dockerfile",$dockerFile)
$id=(git -C $w rev-parse HEAD).Trim()
Write-Host "BUILD_INPUT_READY base=$id api=$((Get-FileHash "$dest\PVHSAUDE.Api.dll").Hash) deps=$((Get-FileHash "$dest\PVHSAUDE.Api.deps.json").Hash)"
