# Etapa 01.30 - Auditoria exclusivamente de leitura do ciclo de homologacao.
# Nao cadastra, ativa, interrompe, remove ou modifica webhooks.
param(
    [switch]$ExigirInativo
)
$ErrorActionPreference = 'Stop'
$secrets = Join-Path $env:APPDATA 'Microsoft\UserSecrets\PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418\secrets.json'
$idFile = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox\webhook-homologacao-id.txt'
if (!(Test-Path -LiteralPath $secrets)) { throw 'User Secrets ausentes neste computador.' }
$settings = Get-Content -LiteralPath $secrets -Raw | ConvertFrom-Json
$secretProp = $settings.PSObject.Properties['Asaas:ApiKey']
if (!$secretProp -or !([string]$secretProp.Value).StartsWith('$aact_hmlg_')) { throw 'Somente API Key de Sandbox aceita.' }
if (!(Test-Path -LiteralPath $idFile)) { throw 'ID local de homologacao ausente. Nao ha webhook associado a este computador.' }
$id = [IO.File]::ReadAllText($idFile).Trim()
if ($id -notmatch '^whk_[a-zA-Z0-9_-]+$' -and $id -notmatch '^webhook_[a-zA-Z0-9_-]+$') {
    throw 'ID local de homologacao com formato inesperado. Verifique antes de prosseguir.'
}
$headers = @{ access_token = [string]$secretProp.Value; 'User-Agent'='PVHSAUDE/1.0'; accept='application/json' }
$all = @()
$offset = 0
do {
    $result = Invoke-RestMethod -Method Get -Uri ("https://api-sandbox.asaas.com/v3/webhooks?limit=100&offset=" + $offset) -Headers $headers -TimeoutSec 25
    $batch = @($result.data | Where-Object { $null -ne $_ })
    $all += $batch
    $offset += $batch.Count
    if ($offset -gt 10000) { throw 'Limite de paginacao excedido.' }
} while ($result.hasMore -and $batch.Count -gt 0)
$matches = @($all | Where-Object { $_.id -eq $id })
if ($matches.Count -ne 1) { throw 'Nao foi encontrado exatamente um webhook com o ID local. Rever conta Sandbox.' }
$w = $matches[0]
$hostName = ([uri]$w.url).Host
$isTemporary = $hostName -like '*.trycloudflare.com'
$enabled = $w.enabled -eq $true
$interrupted = $w.interrupted -eq $true
Write-Host ('Webhook encontrado: ' + $id)
Write-Host ('Habilitado: ' + $enabled + '; Fila interrompida: ' + $interrupted + '; Host: ' + $hostName + '; Tunel efemero: ' + $isTemporary)
if ($enabled -and $isTemporary) {
    Write-Warning 'Webhook ATIVO aponta para tunel temporario: desligar ou corrigir no painel Asaas antes de encerrar o tunel.'
}
if ($ExigirInativo -and $enabled) { throw 'Webhook ainda esta ativo. Encerramento NAO aprovado.' }
if ($ExigirInativo -and !$enabled) { Write-Host 'PASS: cadastro remoto esta inativo; a fila e o historico devem ser revisados no painel Asaas.' }
Write-Host 'Auditoria GET concluida. Nenhuma alteracao remota executada.'
