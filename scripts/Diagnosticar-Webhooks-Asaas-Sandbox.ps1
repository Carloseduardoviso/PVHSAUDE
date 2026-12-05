# Diagnostico somente leitura dos webhooks Asaas Sandbox.
# Sem criar, ativar, editar, excluir, imprimir tokens ou consultar dados financeiros.
$ErrorActionPreference = 'Stop'
$apiSecrets = Join-Path $env:APPDATA 'Microsoft\UserSecrets\PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418\secrets.json'
if (!(Test-Path -LiteralPath $apiSecrets)) { throw 'User Secrets locais nao encontrados.' }
$settings = Get-Content -LiteralPath $apiSecrets -Raw | ConvertFrom-Json
$keyProp = $settings.PSObject.Properties['Asaas:ApiKey']
if (!$keyProp -or [string]::IsNullOrWhiteSpace($keyProp.Value) -or
    !$keyProp.Value.StartsWith('$aact_hmlg_')) {
    throw 'Credencial de Sandbox ausente ou nao reconhecida.'
}
$headers = @{ access_token = [string]$keyProp.Value; 'User-Agent' = 'PVHSAUDE/1.0'; accept = 'application/json' }
$all = New-Object 'System.Collections.Generic.List[object]'
$offset = 0
do {
    $uri = "https://api-sandbox.asaas.com/v3/webhooks?limit=100&offset=$offset"
    $result = Invoke-RestMethod -Method Get -Uri $uri -Headers $headers -TimeoutSec 25
    $batch = @($result.data | Where-Object { $null -ne $_ })
    foreach ($item in $batch) { $all.Add($item) }
    $offset += $batch.Count
    if ($offset -gt 10000) { throw 'Paginacao excessiva; diagnostico interrompido.' }
} while ($result.hasMore -and $batch.Count -gt 0)
Write-Host ('Conta Sandbox: ' + $all.Count + ' webhook(s) encontrado(s).')
$localIdFile = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox\webhook-homologacao-id.txt'
$localId = if (Test-Path -LiteralPath $localIdFile) { [IO.File]::ReadAllText($localIdFile).Trim() } else { '' }
$foundLocal = $false
foreach ($w in $all) {
    $urlHost = 'invalido'
    try { $urlHost = ([uri]$w.url).Host } catch {}
    $match = ($localId -and $w.id -eq $localId)
    if ($match) { $foundLocal = $true }
    $temporary = ($urlHost -like '*.trycloudflare.com')
    $state = if ($w.enabled -eq $true) { 'ATIVO' } else { 'INATIVO' }
    Write-Host ('Webhook: '+ $w.id + ' | '+ $state + ' | host='+$urlHost+' | temporario='+$temporary+' | local='+[bool]$match)
    if ($w.enabled -eq $true -and $temporary) {
        Write-Warning 'Webhook ativo usa tunel efemero; conferir se endpoint permanece acessivel e planejar desativacao.'
    }
}
if ($localId -and !$foundLocal) {
    Write-Warning 'ID de homologacao armazenado localmente nao foi encontrado na API Sandbox; revisar cadastro e nao repetir POST sem conciliacao.'
}
Write-Host 'Diagnostico somente GET concluido. Nenhuma configuracao foi alterada.'
