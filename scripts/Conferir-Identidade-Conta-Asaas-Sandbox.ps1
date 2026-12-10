[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
. (Join-Path $PSScriptRoot 'Asaas-IdentidadeRemota.ps1')
$project = Join-Path $PSScriptRoot '..\src\Api\PVHSAUDE.Api.csproj'
[xml]$xml = Get-Content -LiteralPath $project -Raw
$id = @($xml.Project.PropertyGroup | ForEach-Object { $_.UserSecretsId } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) | Select-Object -First 1
if (-not $id) { throw 'UserSecretsId da API ausente.' }
$secretsPath = Join-Path $env:APPDATA ('Microsoft\UserSecrets\' + $id + '\secrets.json')
if (-not (Test-Path -LiteralPath $secretsPath)) { throw 'User Secrets locais ausentes.' }
$settings = Get-Content -LiteralPath $secretsPath -Raw | ConvertFrom-Json
function Get-LocalValue([string]$name) {
    $fromEnv = [Environment]::GetEnvironmentVariable($name.Replace(':','__'))
    if (-not [string]::IsNullOrEmpty($fromEnv)) { return [string]$fromEnv }
    $property = $settings.PSObject.Properties[$name]
    if ($null -ne $property) { return [string]$property.Value }
    $node = $settings
    foreach ($part in $name.Split(':')) {
        if ($null -eq $node -or $null -eq $node.PSObject.Properties[$part]) { return $null }
        $node = $node.PSObject.Properties[$part].Value
    }
    if ($null -eq $node) { return $null }
    return [string]$node
}
$keyOld = Get-LocalValue 'Asaas:ApiKey'
$keyNew = Get-LocalValue 'Asaas:Sandbox:ApiKey'
$keyProd = Get-LocalValue 'Asaas:Production:ApiKey'
$key = if (-not [string]::IsNullOrEmpty($keyNew)) { $keyNew } else { $keyOld }
$expected = Get-LocalValue 'Asaas:Sandbox:RemoteAccountId'
if ((Get-LocalValue 'Asaas:Environment') -cne 'Sandbox' -or
    (Get-LocalValue 'Asaas:SandboxWritesEnabled') -eq 'true' -or
    (Get-LocalValue 'Asaas:SandboxFinancialPostingEnabled') -eq 'true' -or
    (Get-LocalValue 'Asaas:SandboxWorkerEnabled') -eq 'true' -or
    -not [string]::IsNullOrEmpty($keyProd) -or
    [string]::IsNullOrWhiteSpace($key) -or
    -not $key.StartsWith('$aact_hmlg_') -or
    (-not [string]::IsNullOrWhiteSpace($keyOld) -and
     -not [string]::IsNullOrWhiteSpace($keyNew) -and
     -not [string]::Equals($keyOld,$keyNew,[StringComparison]::Ordinal))) {
    throw 'Configuracao de ambiente/credenciais insegura; consulta remota bloqueada.'
}
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$http = [System.Net.Http.HttpClient]::new($handler)
$http.Timeout = [TimeSpan]::FromSeconds(20)
try {
    $request = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::Get,
        'https://api-sandbox.asaas.com/v3/myAccount/status/')
    try {
        $null = $request.Headers.TryAddWithoutValidation('access_token', $key)
        $request.Headers.UserAgent.ParseAdd('PVHSAUDE/1.0')
        $response = $http.SendAsync($request).GetAwaiter().GetResult()
        try {
            if (-not $response.IsSuccessStatusCode) {
                Write-Host ('BLOQUEADO: consulta identidade HTTP ' + [int]$response.StatusCode)
                exit 2
            }
            $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() |
                ConvertFrom-Json
            $remotePresent = $null -ne $body.PSObject.Properties['id'] -and
                $body.PSObject.Properties['id'].Value -is [string] -and
                -not [string]::IsNullOrWhiteSpace([string]$body.id)
            if (-not $remotePresent) {
                Write-Host 'BLOQUEADO: consulta remota nao retornou ID de conta valido.'
                exit 2
            }
            Write-Host 'PASS: Asaas Sandbox retornou identificador de conta (valor oculto).'
            if ([string]::IsNullOrWhiteSpace($expected)) {
                Write-Host 'PENDENTE: Asaas:Sandbox:RemoteAccountId nao configurado nos segredos protegidos.'
                exit 2
            }
            if (-not (Test-AsaasIdentidadeRemota -Resposta $body -Esperado $expected)) {
                Write-Host 'BLOQUEADO: identidade real da conta difere da configuracao.'
                exit 2
            }
            Write-Host 'PASS: identidade remota corresponde ao ambiente Sandbox configurado.'
        } finally { $response.Dispose() }
    } finally { $request.Dispose() }
} finally {
    $http.Dispose(); $handler.Dispose()
    $key = $null; $keyOld = $null; $keyNew = $null; $keyProd = $null
    $settings = $null; $expected = $null
}
