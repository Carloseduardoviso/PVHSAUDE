param(
    [Parameter(Mandatory = $true)][ValidatePattern('^https://[a-z0-9-]+[.]trycloudflare[.]com$')][string]$BaseUrl
)
$ErrorActionPreference = 'Stop'
$uri = $BaseUrl.TrimEnd('/') + '/api/integracoes/asaas/webhook'
$tokenFile = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox\webhook-receiver.token'
if (-not (Test-Path -LiteralPath $tokenFile)) { throw 'Token local do receptor nao existe.' }
$token = [IO.File]::ReadAllText($tokenFile).Trim()
if ($token.Length -lt 32 -or $token.Length -gt 255) { throw 'Token de receptor invalido.' }
function Assert-HttpError([scriptblock]$request, [int]$expected, [string]$label) {
    try { & $request | Out-Null; throw "FALHA: $label foi aceito" }
    catch {
        $status = [int]$_.Exception.Response.StatusCode
        if ($status -ne $expected) { throw "FALHA: $label - HTTP $status, esperado $expected" }
        Write-Host "PASS: $label -> HTTP $status"
    }
}
$health = Invoke-WebRequest -UseBasicParsing -Uri ($BaseUrl + '/health') -TimeoutSec 15
if ($health.StatusCode -ne 200) { throw 'Health check falhou.' }
Write-Host 'PASS: HTTPS /health -> 200'
$eventId = 'evt_https_' + [guid]::NewGuid().ToString('N')
$body = @{ id = $eventId; event = 'PAYMENT_RECEIVED'; payment = @{ id = 'pay_sintetico_https' } } | ConvertTo-Json -Compress
Assert-HttpError { Invoke-WebRequest -UseBasicParsing -Uri $uri -Method Post -Body $body -ContentType 'application/json' -TimeoutSec 15 } 401 'Ausencia de token'
$headers = @{ 'asaas-access-token' = $token }
$a = Invoke-WebRequest -UseBasicParsing -Uri $uri -Method Post -Body $body -ContentType 'application/json' -Headers $headers -TimeoutSec 15
$b = Invoke-WebRequest -UseBasicParsing -Uri $uri -Method Post -Body $body -ContentType 'application/json' -Headers $headers -TimeoutSec 15
if ($a.StatusCode -ne 200 -or $b.StatusCode -ne 200) { throw 'POST autenticado/reentrega nao retornaram 200.' }
Write-Host 'PASS: Evento autentico e reentrega -> 200/200'
$cs = 'Server=(localdb)\MSSQLLocalDB;Database=PVHSAUDE_AsaasWebhook_RecepcaoIsolada_Conta02;Integrated Security=True;TrustServerCertificate=True'
$conn = New-Object System.Data.SqlClient.SqlConnection($cs)
try {
    $conn.Open()
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = 'SELECT COUNT(*) FROM [AsaasEventoWebhook] WHERE [EventoId]=@id AND [ProcessadoEmUtc] IS NULL'
    $null = $cmd.Parameters.Add('@id', [Data.SqlDbType]::NVarChar, 150)
    $cmd.Parameters['@id'].Value = $eventId
    $count = $cmd.ExecuteScalar()
    if ($count -ne 1) { throw "Evento duplicado ou conciliado: $count" }
    Write-Host 'PASS: Evento unico na inbox SQL isolada, sem baixa'
} finally { $conn.Dispose() }
Write-Host 'Homologacao HTTPS sintetica concluida. Nenhuma chamada real recebida do Asaas.'
