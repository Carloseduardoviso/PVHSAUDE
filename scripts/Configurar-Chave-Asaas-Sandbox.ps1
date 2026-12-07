# Executar no PowerShell LOCAL do computador autorizado.
# A chave so e lida neste computador; nunca e passada por argumento da linha de comando.
$ErrorActionPreference = 'Stop'
$projeto = Join-Path $PSScriptRoot '..\src\Api\PVHSAUDE.Api.csproj'
if (-not (Test-Path -LiteralPath $projeto)) { throw 'Projeto PVHSAUDE nao encontrado ao lado dos scripts.' }
$projeto = (Resolve-Path -LiteralPath $projeto).Path
$secure = Read-Host 'Cole a NOVA chave do Asaas Sandbox (nao sera exibida)' -AsSecureString
$valor = [System.Net.NetworkCredential]::new('', $secure).Password
if (-not $valor.StartsWith('$aact_hmlg_')) {
    Remove-Variable valor,secure -ErrorAction SilentlyContinue
    throw 'Esta chave nao parece ser do Asaas Sandbox; nada foi salvo.'
}
$id = ([xml](Get-Content $projeto -Raw)).Project.PropertyGroup.UserSecretsId |
    Where-Object { $_ } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($id)) { throw 'UserSecretsId ausente.' }
$path = Join-Path $env:APPDATA ('Microsoft\UserSecrets\' + $id + '\secrets.json')
$dir = Split-Path $path
New-Item -ItemType Directory -Path $dir -Force | Out-Null
$json = if (Test-Path $path) { Get-Content $path -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
$json | Add-Member -NotePropertyName 'Asaas:ApiKey' -NotePropertyValue $valor -Force
$json | Add-Member -NotePropertyName 'Asaas:Enabled' -NotePropertyValue 'true' -Force
$json | Add-Member -NotePropertyName 'Asaas:Environment' -NotePropertyValue 'Sandbox' -Force
$json | Add-Member -NotePropertyName 'Asaas:SandboxReadProbeEnabled' -NotePropertyValue 'true' -Force
$json | Add-Member -NotePropertyName 'Asaas:SandboxWritesEnabled' -NotePropertyValue 'false' -Force
$json | Add-Member -NotePropertyName 'Asaas:SandboxFinancialPostingEnabled' -NotePropertyValue 'false' -Force
$json | Add-Member -NotePropertyName 'Asaas:SandboxWorkerEnabled' -NotePropertyValue 'false' -Force
$json | ConvertTo-Json -Depth 12 | Set-Content $path -Encoding UTF8
Remove-Variable valor, secure, json -ErrorAction SilentlyContinue
Write-Host 'Credencial Sandbox e diagnostico de leitura configurados nos User Secrets locais.' -ForegroundColor Green
Write-Host 'Escritas, baixas financeiras e worker mantidos DESABILITADOS.'
