param(
    [Parameter(Mandatory)][ValidatePattern('^https://[a-z0-9-]+[.]trycloudflare[.]com$')][string]$BaseUrl,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$EmailAlerta,
    [switch]$ConfirmarCadastro
)
$ErrorActionPreference = 'Stop'
if ($EmailAlerta -notmatch '^[^\s@]+@[^\s@]+\.[^\s@]+$') { throw 'Email de alerta invalido.' }
# O endereço deve ser revalidado no momento da criação. Quick Tunnels são efêmeros.
if (-not $ConfirmarCadastro) { Write-Host 'PREVIEW: sem autorizacao de escrita; nenhum webhook sera criado.' }
$apiSecrets = Join-Path $env:APPDATA 'Microsoft\UserSecrets\PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418\secrets.json'
$tokenFile = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox\webhook-receiver.token'
if (!(Test-Path $apiSecrets) -or !(Test-Path $tokenFile)) { throw 'Credenciais locais de Sandbox incompletas.' }
$settings = Get-Content $apiSecrets -Raw | ConvertFrom-Json
$keyProp = $settings.PSObject.Properties['Asaas:ApiKey']
$key = if ($null -ne $keyProp) { [string]$keyProp.Value } else { '' }
$token = [IO.File]::ReadAllText($tokenFile).Trim()
if (!$key.StartsWith('$aact_hmlg_')) { throw 'Apenas API Key de Sandbox e permitida.' }
foreach ($flag in @('Asaas:SandboxWritesEnabled','Asaas:SandboxFinancialPostingEnabled','Asaas:SandboxWorkerEnabled')) {
    $value = $settings.PSObject.Properties[$flag]
    if ($null -eq $value -or ([string]$value.Value).ToLowerInvariant() -ne 'false') {
        throw ($flag + ' precisa estar explicitamente false para o cadastro isolado.')
    }
}
if ($token.Length -lt 32 -or $token.Length -gt 255 -or $token -match '\s' -or $token -eq $key) { throw 'Token de webhook invalido.' }
$target = $BaseUrl.TrimEnd('/') + '/api/integracoes/asaas/webhook'
Write-Host ('Endpoint de teste: ' + $target)
Write-Host 'Eventos: PAYMENT_RECEIVED, PAYMENT_CONFIRMED, PAYMENT_REFUNDED, PAYMENT_REFUND_IN_PROGRESS'
Write-Host 'Cadastro pretendido: DESABILITADO e fila interrompida para evitar entregas apos expiracao do tunel.'
$headers = @{ access_token=$key; 'User-Agent'='PVHSAUDE/1.0'; accept='application/json' }
$existing = Invoke-RestMethod -Method Get -Uri 'https://api-sandbox.asaas.com/v3/webhooks?limit=100&offset=0' -Headers $headers -TimeoutSec 25
if ($null -eq $existing -or $null -eq $existing.PSObject.Properties['data'] -or
    $null -eq $existing.PSObject.Properties['hasMore'] -or $existing.hasMore -isnot [bool] -or
    $null -eq $existing.data) {
    throw 'Listagem de webhooks incompleta; cadastro automatico bloqueado.'
}
$entries = @($existing.data | Where-Object { $null -ne $_ })
if ($existing.hasMore -or $entries.Count -gt 0) {
    Write-Host ('Webhooks encontrados na primeira pagina: ' + $entries.Count + '; paginasAdicionais=' + $existing.hasMore)
    throw 'Cadastro automatico interrompido: revisar todos os webhooks existentes antes de adicionar.'
}
$health = Invoke-WebRequest -Uri ($BaseUrl.TrimEnd('/') + '/health') -UseBasicParsing -TimeoutSec 20
if ($health.StatusCode -ne 200 -or $health.Content -notmatch 'sandbox-only' -or $health.Content -notmatch '"financeiro":"disabled"') {
    throw 'Endpoint temporario nao confirmou ambiente isolado e financeiro desabilitado.'
}
# Garante que a rota de webhook responde 401 sem o segredo, sem criar eventos.
try {
    Invoke-WebRequest -Uri $target -Method Post -UseBasicParsing -ContentType 'application/json' -Body '{}' -TimeoutSec 20 -ErrorAction Stop | Out-Null
    throw 'Endpoint publico aceitou POST nao autenticado.'
} catch {
    $status = [int]$_.Exception.Response.StatusCode
    if ($status -ne 401) { throw "Endpoint nao confirmou autenticacao obrigatoria; HTTP $status" }
}
Write-Host 'PASS: Endpoint HTTPS isolado; financeiro desabilitado; POST sem token rejeitado. API Sandbox autenticada.'
if (!$ConfirmarCadastro) {
    Write-Host 'MODO PREVIEW: nenhum webhook criado. Use -ConfirmarCadastro somente durante a janela de homologacao.'
    return
}
$body = @{
    name = 'PVHSAUDE Sandbox Homologacao Temporaria'
    url = $target
    email = $EmailAlerta
    enabled = $false
    interrupted = $true
    authToken = $token
    apiVersion = 3
    sendType = 'SEQUENTIALLY'
    events = @('PAYMENT_RECEIVED','PAYMENT_CONFIRMED','PAYMENT_REFUNDED','PAYMENT_REFUND_IN_PROGRESS')
} | ConvertTo-Json -Depth 6 -Compress
$headers['Content-Type'] = 'application/json'
$created = Invoke-RestMethod -Uri 'https://api-sandbox.asaas.com/v3/webhooks' -Method Post -Headers $headers -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 25
if (!$created.id) { throw 'Asaas nao retornou identificador do webhook. Verificar cadastro remotamente antes de repetir o POST.' }
# Nunca repetir POST automaticamente se resposta ou rede ficarem inconclusivas.
$recordDir = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox'
$record = Join-Path $recordDir 'webhook-homologacao-id.txt'
if (!(Test-Path $recordDir)) { New-Item -ItemType Directory -Force -Path $recordDir | Out-Null }
[IO.File]::WriteAllText($record, [string]$created.id, [Text.UTF8Encoding]::new($false))
Write-Host ('Webhook Sandbox criado em estado inativo: ' + $created.id)
Write-Host 'ID de homologacao salvo apenas no perfil local. Conferir antes de ativar ou excluir.'
Write-Host 'IMPORTANTE: webhook DESATIVADO nao enfileira eventos. O recebimento real depende da ativacao controlada com tunel ativo.'
