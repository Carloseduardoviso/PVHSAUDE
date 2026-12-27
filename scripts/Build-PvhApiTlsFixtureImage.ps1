$ErrorActionPreference='Stop'
$root='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Api-Build-aa7fcb6\context'
$ctx='desktop-linux';$tag='pvh-tls-api-base:aa7fcb6'
$base='mcr.microsoft.com/dotnet/aspnet@sha256:3ffdf0657148df352d2154424a051dc1db6be4ace53f55399a683ca78d44d2d6'
if($env:DOCKER_HOST -or $env:DOCKER_CONTEXT -or (docker context show) -cne $ctx){throw 'CONTEXT'}
$builder=(docker --context $ctx buildx inspect desktop-linux | Out-String)
if($LASTEXITCODE -ne 0 -or $builder -notmatch '(?m)^Driver:\s+docker\s*$' -or $builder -notmatch '(?m)^Endpoint:\s+desktop-linux\s*$'){throw 'BUILDER_IDENTITY'}
$meta=docker --context $ctx image inspect $base --format '{{.Id}}|{{.Os}}|{{.Architecture}}'
if($LASTEXITCODE -ne 0 -or $meta -cne 'sha256:3ffdf0657148df352d2154424a051dc1db6be4ace53f55399a683ca78d44d2d6|linux|amd64'){throw 'BASE_PIN'}
$probe=docker --context $ctx image inspect --format '{{.Id}}' $tag 2>&1
if($LASTEXITCODE -eq 0 -or ($probe|Out-String) -notmatch '(?i)no such image|no such object'){throw 'TAG_NOT_ABSENT'}
$entries=@(Get-ChildItem -LiteralPath $root -Recurse -Force)
if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'REPARSE'}
$records=@($entries|Where-Object {!$_.PSIsContainer}|ForEach-Object{[IO.Path]::GetRelativePath($root,$_.FullName).Replace('\','/')+'|'+$_.Length+'|'+(Get-FileHash -LiteralPath $_.FullName).Hash})
[Array]::Sort($records,[StringComparer]::Ordinal)
$digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($records -join "`n")))
if($records.Count -ne 89 -or $digest -cne '37DBBE58E03A8878A02C671B90E55F8CE1A9B6DE5937BA45B4369D088947A820'){throw 'CONTEXT_PIN_CHANGED'}
if([IO.File]::ReadAllText("$root\app\appsettings.json") -cne '{}'){throw 'CONFIG_NOT_SYNTHETIC'}
foreach($i in 1..3){
 $cpu=(Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'").PercentProcessorTime;$mem=(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory
 $actions=@(Get-CimInstance Win32_Process | Where-Object {$_.ProcessId -ne $PID -and $_.Name -match '^(dotnet|msbuild|testhost|vstest.console|java|node|python|pwsh|powershell|cmd)(\.exe)?$' -and $_.CommandLine -match '(?i)(?:^|\s)(?:build|test|restore|publish|--test|--runInBand)(?:\s|$)|testhost|vstest|gradle|jest|vitest|tsc\.js|vite\.js|npm-cli\.js|pnpm\.cjs|graphify'}).Count
 Write-Host "GUARD $i CPU=$cpu FREE=$mem ACTION=$actions"
 if($cpu -ge 80 -or $mem -lt 8388608 -or $actions -gt 0 -or (Get-PSDrive C).Free -lt 10GB -or @(Get-ScheduledTask -TaskName 'RAC-SQL-Backup-*'|Where-Object State -eq Running).Count){throw 'RESOURCE_GUARD'}
 if($i -lt 3){Start-Sleep -Seconds 8}
}
$log='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Audit\PVH-TLS-Api-Build-aa7fcb6\base-build.log'
docker --context $ctx buildx build --builder desktop-linux --load --platform linux/amd64 --network=none --pull=false --provenance=false --sbom=false --no-cache --label 'pvh.tls.api.base=aa7fcb6bfac3538f563e4ceeab94682e37834fd4' -t $tag $root > $log 2>&1
if($LASTEXITCODE -ne 0){Write-Host 'BASE_BUILD_FAILED';exit 2}
$actual=docker --context $ctx image inspect --format '{{.Id}}|{{.Os}}|{{.Architecture}}|{{if index .Config "User"}}{{index .Config "User"}}{{end}}|{{index .Config.Labels "pvh.tls.api.base"}}' $tag
if($LASTEXITCODE -ne 0 -or $actual -cnotmatch '^sha256:[a-f0-9]{64}\|linux\|amd64\|\|aa7fcb6bfac3538f563e4ceeab94682e37834fd4$'){throw 'BUILT_IDENTITY'}
Write-Host "BASE_BUILD_OK $actual"
