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
if (!(Test-Path -LiteralPath $idFile)) {
    Write-Host 'ID local ausente: auditoria global de estado, sem associar webhook a este computador.'
    $id = ''
} else {
    $id = [IO.File]::ReadAllText($idFile).Trim()
    if ($id -notmatch '^(whk_|webhook_)[a-zA-Z0-9_-]+$') {
        throw 'ID local de homologacao com formato inesperado. Verifique antes de prosseguir.'
    }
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
Write-Host ('Conta Sandbox: ' + $all.Count + ' webhook(s).')
if ($id) {
    $matches = @($all | Where-Object { $_.id -eq $id })
    if ($matches.Count -ne 1) { throw 'ID local nao corresponde a exatamente um webhook remoto; revise a conta Sandbox.' }
    Write-Host ('ID local localizado: ' + $id)
}
# Auditar TODOS os cadastros sempre; um webhook ativo fora do ID local tambem bloqueia o encerramento.
$activeCount = 0
$interruptedCount = 0
foreach ($w in $all) {
    $hostName = 'URL_INVALIDA'
    try { $hostName = ([uri]$w.url).Host } catch {}
    $isTemporary = $hostName -like '*.trycloudflare.com'
    $enabled = $w.enabled -eq $true
    $interrupted = $w.interrupted -eq $true
    if ($enabled) { $activeCount++ }
    if ($interrupted) { $interruptedCount++ }
    Write-Host ('Webhook: ' + $w.id + '; habilitado=' + $enabled + '; interrompido=' + $interrupted + '; host=' + $hostName + '; tunelTemporario=' + $isTemporary)
    if ($enabled -and $isTemporary) {
        Write-Warning 'Webhook ATIVO aponta para tunel temporario: desligar ou corrigir no painel Asaas antes de encerrar o tunel.'
    }
}
Write-Host ('Resumo global: ativos=' + $activeCount + '; filasInterrompidas=' + $interruptedCount + '.')
if ($interruptedCount -gt 0) { Write-Warning 'Ha fila(s) interrompida(s). Inspecione as falhas e a situacao no painel Asaas; nao reative automaticamente.' }
if ($ExigirInativo -and $activeCount -gt 0) { throw ('Encerramento NAO aprovado: ' + $activeCount + ' webhook(s) ativo(s) na conta Sandbox.') }
if ($ExigirInativo) { Write-Host 'PASS: nenhum webhook habilitado na conta Sandbox; fila e historico ainda exigem revisao no painel Asaas.' }
Write-Host 'Auditoria GET concluida. Nenhuma alteracao remota executada.'
