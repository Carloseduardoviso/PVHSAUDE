param([switch]$PrepararBanco)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\tests\AsaasWebhook.Homologacao\AsaasWebhook.Homologacao.csproj'
$folder = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox'
$tokenFile = Join-Path $folder 'webhook-receiver.token'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
if (-not (Test-Path $tokenFile)) {
  $bytes = New-Object byte[] 48
  [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
  $token = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+','-').Replace('/','_')
  [IO.File]::WriteAllText($tokenFile, $token, [Text.UTF8Encoding]::new($false))
  $acl = Get-Acl $tokenFile
  $acl.SetAccessRuleProtection($true,$false)
  $account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
  $rule = New-Object Security.AccessControl.FileSystemAccessRule($account,'FullControl','Allow')
  $acl.SetAccessRule($rule)
  Set-Acl -Path $tokenFile -AclObject $acl
}
Write-Host 'Token exclusivo de webhook armazenado no perfil local; nao exibido.'
if ($PrepararBanco) {
  Write-Host 'Preparando somente o banco LocalDB exclusivo de recepcao...'
  dotnet run --project $project -c Release --no-build -- --prepare-db
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
Write-Host 'Receptor permanece desligado. Inicie apenas para homologacao:'
Write-Host 'dotnet run --project tests/AsaasWebhook.Homologacao -c Release --no-build -- --listen'
Write-Host 'Copie o token diretamente do arquivo local para o painel Asaas Sandbox, sem envia-lo ao chat.'
