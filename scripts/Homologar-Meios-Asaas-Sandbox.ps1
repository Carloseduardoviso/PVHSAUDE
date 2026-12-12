[CmdletBinding()]
param([switch]$Executar)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
[xml]$api = Get-Content (Join-Path $repo 'src\Api\PVHSAUDE.Api.csproj') -Raw
$id = @($api.Project.PropertyGroup | ForEach-Object { $_.UserSecretsId } | Where-Object { $_ })[0]
if (-not $id) { throw 'UserSecretsId ausente.' }
$secretFile = Join-Path $env:APPDATA ("Microsoft\UserSecrets\$id\secrets.json")
if (-not (Test-Path $secretFile)) { throw 'Credencial Sandbox indisponivel.' }
$secrets = Get-Content $secretFile -Raw | ConvertFrom-Json
$key = [string]$secrets.PSObject.Properties['Asaas:ApiKey'].Value
if (-not $key.StartsWith('$aact_hmlg_') -or $key.Length -lt 22) {
    throw 'Credencial incompatível; somente Sandbox autorizado.'
}
$headers = @{ access_token = $key; 'User-Agent' = 'PVHSAUDE-HMLG/1.0'; Accept = 'application/json' }
$base = 'https://api-sandbox.asaas.com/v3/'
$prefix = 'pvh-hmlg-meios-20261212'
function Request($method, $route, $body = $null) {
    $args = @{ Method = $method; Uri = ($base + $route); Headers = $headers; TimeoutSec = 25; ErrorAction = 'Stop' }
    if ($body) { $args.ContentType = 'application/json'; $args.Body = ConvertTo-Json -InputObject $body -Depth 6 -Compress }
    try { Invoke-RestMethod @args }
    catch {
        Write-Output ('Falha na operacao ' + $method + ' ' + $route.Split('?')[0])
        throw 'Operacao interrompida. Nao repetir POST sem conciliacao por externalReference.'
    }
}
function Encontrar($tipo, $referencia) {
    $r = Request 'Get' ($tipo + '?externalReference=' + [uri]::EscapeDataString($referencia) + '&limit=2&offset=0')
    if ($r.hasMore -or @($r.data).Count -gt 1) { throw "Referencia $tipo ambigua; operacao bloqueada." }
    $item = @($r.data) | Select-Object -First 1
    if ($item -and $item.externalReference -ne $referencia) { throw 'Resposta remota divergente.' }
    return $item
}
$clienteRef = "$prefix-cliente"
$customer = Encontrar 'customers' $clienteRef
if (-not $customer) {
    if (-not $Executar) { Write-Output 'CLIENTE: ausente; criacao em modo leitura bloqueada.' }
    else {
        $customer = Request 'Post' 'customers' @{
            name = 'PVH SAUDE HOMOLOGACAO DE PAGAMENTOS'
            cpfCnpj = '52998224725'
            email = 'pvhsaude-hmlg@example.invalid'
            externalReference = $clienteRef
            notificationDisabled = $true
        }
        if ($customer.externalReference -ne $clienteRef -or -not $customer.id) {
            throw 'Identidade do cliente Sandbox divergente.'
        }
        Write-Output 'CLIENTE: cadastrado no Sandbox.'
    }
} else { Write-Output 'CLIENTE: referencia ja existente no Sandbox.' }
foreach ($meio in @('BOLETO','CREDIT_CARD')) {
    $ref = "$prefix-$($meio.ToLowerInvariant())"
    $payment = Encontrar 'payments' $ref
    if (-not $payment) {
        if (-not $Executar) { Write-Output ($meio + ': ausente; nenhuma cobranca foi criada.'); continue }
        if (-not $customer -or -not $customer.id) { throw 'Cliente Sandbox nao resolvido.' }
        $payment = Request 'Post' 'payments' @{
            customer = [string]$customer.id
            billingType = $meio
            value = 10.00
            dueDate = (Get-Date).AddDays(7).ToString('yyyy-MM-dd')
            description = "TESTE CONTROLADO PVH SAUDE - $meio - NAO PAGAR"
            externalReference = $ref
        }
        if ($payment.externalReference -ne $ref -or $payment.billingType -ne $meio) {
            throw 'Resposta de cobranca divergente; nao emitir novamente sem investigacao.'
        }
        Write-Output ($meio + ': criado no Sandbox.')
    } else { Write-Output ($meio + ': cobranca preexistente reutilizada.') }
    if ($payment.id) {
        $remote = Request 'Get' ('payments/' + [uri]::EscapeDataString([string]$payment.id))
        if ($remote.externalReference -ne $ref -or $remote.billingType -ne $meio) {
            throw 'Cobranca consultada nao coincide com referencia e modalidade.'
        }
        Write-Output ($meio + ': status=' + $remote.status + '; valor_conferido=' + ($remote.value -eq 10) + '; modalidade_conferida=SIM')
        if ($meio -eq 'BOLETO') {
            try {
                $linha = Request 'Get' ('payments/' + [uri]::EscapeDataString([string]$payment.id) + '/identificationField')
                Write-Output ('BOLETO: linha_digitavel_disponivel=' + [bool]($linha.identificationField))
            } catch { Write-Output 'BOLETO: linha digitavel nao confirmada.' }
        } else {
            $url = [string]$remote.invoiceUrl
            $valida = $false
            try { $u = [uri]$url; $valida = $u.Scheme -eq 'https' -and $u.Host -eq 'sandbox.asaas.com' } catch { }
            Write-Output ('CREDIT_CARD: fatura_hospedada_oficial=' + $valida)
        }
    }
}
Write-Output ('MODO=' + $(if($Executar){'SANDBOX_TESTE_COM_ESCRITA'}else{'SOMENTE_LEITURA'}))
