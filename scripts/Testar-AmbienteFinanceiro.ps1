$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$database='PVHSAUDE_Homologacao_0404_20261203'
$connection="Server=(localdb)\MSSQLLocalDB;Database=$database;Integrated Security=True;TrustServerCertificate=True"
if(Get-NetTCPConnection -LocalPort 15041,15042 -State Listen -ErrorAction SilentlyContinue){throw 'Portas ocupadas'}
$logs=Join-Path $env:TEMP ('PVHSAUDE-homologacao-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $logs | Out-Null
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:DOTNET_ENVIRONMENT='Development'
$env:ConnectionStrings__DefaultConnection=$connection
$env:Email__Enabled='false'
$env:Email__EmailSenha=''
$env:Jwt__SecretKey=([Guid]::NewGuid().ToString('N')+[Guid]::NewGuid().ToString('N'))
$env:Jwt__Issuer='PVHSAUDE-Homologacao'
$env:Jwt__Audience='PVHSAUDE-Homologacao'
$env:AuditoriaSeguranca__Diretorio=Join-Path $logs 'auditoria'
$env:Api__BaseUrl='http://127.0.0.1:15041/'
& dotnet build "$root/tests/Usuario.FormTests/Usuario.FormTests.csproj" -m:1 --verbosity quiet
if($LASTEXITCODE -ne 0){throw 'Compilacao dos testes falhou'}
$api=$null;$web=$null
try {
 $api=Start-Process dotnet -ArgumentList 'run --no-build --no-launch-profile --urls http://127.0.0.1:15041' -WorkingDirectory "$root\src\Api" -RedirectStandardOutput "$logs\api.log" -RedirectStandardError "$logs\api.err" -PassThru
 $web=Start-Process dotnet -ArgumentList 'run --no-build --no-launch-profile --urls https://localhost:15042' -WorkingDirectory "$root\src\Web" -RedirectStandardOutput "$logs\web.log" -RedirectStandardError "$logs\web.err" -PassThru
 foreach($url in @('http://127.0.0.1:15041/health','https://localhost:15042/health')){
  $ok=$false
  for($i=0;$i -lt 40;$i++){
   & curl.exe -k -s -f --max-time 2 $url | Out-Null
   if($LASTEXITCODE -eq 0){$ok=$true;break}
   Start-Sleep -Seconds 1
  }
  if(!$ok){throw "Health falhou: $url; logs: $logs"}
  Write-Output "PASS $url"
 }
 foreach($path in @('indicadores','contratos','mensalidades','inadimplencia')){
  $status=& curl.exe -s -o NUL -w '%{http_code}' --max-time 5 "http://127.0.0.1:15041/api/financeiro/$path"
  if($status -ne '401'){throw "Financeiro anonimo: $path retornou $status"}
  Write-Output "PASS financeiro anonimo: $path HTTP 401"
 }
 & dotnet "$root/tests/Usuario.FormTests/bin/Debug/net10.0/Usuario.FormTests.dll" --financeiro-login-http
 if($LASTEXITCODE -ne 0){throw 'Teste de login financeiro falhou'}
 Write-Output "Banco: $database; logs: $logs"
} finally {
 foreach($p in @($api,$web)){if($null -ne $p -and !$p.HasExited){& taskkill.exe /PID $p.Id /T /F | Out-Null}}
}
