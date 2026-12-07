# Diagnostico somente GET para a conta Asaas Sandbox.
# Nao imprime credenciais, CPF, chave Pix ou detalhes de titulares.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$project = Join-Path $PSScriptRoot '..\src\Api\PVHSAUDE.Api.csproj'
[xml]$xml = Get-Content $project -Raw
$id = @($xml.Project.PropertyGroup | ForEach-Object { $_.UserSecretsId } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) | Select-Object -First 1
$path = Join-Path $env:APPDATA ('Microsoft\UserSecrets\' + $id + '\secrets.json')
if (-not (Test-Path $path)) { throw 'Credencial Sandbox nao instalada.' }
$settings = Get-Content $path -Raw | ConvertFrom-Json
$key = $settings.PSObject.Properties['Asaas:ApiKey'].Value
if ([string]::IsNullOrEmpty($key) -or -not $key.StartsWith('$aact_hmlg_')) {
    throw 'Somente chave de homologacao e permitida.'
}
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$http = [System.Net.Http.HttpClient]::new($handler)
$http.Timeout = [TimeSpan]::FromSeconds(25)
try {
    foreach ($rota in @('myAccount/status/','pix/addressKeys')) {
        $request = [System.Net.Http.HttpRequestMessage]::new(
            [System.Net.Http.HttpMethod]::Get,
            'https://api-sandbox.asaas.com/v3/' + $rota
        )
        $null = $request.Headers.TryAddWithoutValidation('access_token', $key)
        $request.Headers.UserAgent.ParseAdd('PVHSAUDE/1.0')
        try {
            $response = $http.SendAsync($request).GetAwaiter().GetResult()
            try {
                Write-Host ('Rota '+$rota+' HTTP '+[int]$response.StatusCode)
                if ($response.IsSuccessStatusCode) {
                    $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
                    if ($rota -eq 'myAccount/status/') {
                        foreach ($field in @('general','commercialInfo','bankAccountInfo','documentation')) {
                            $prop=$body.PSObject.Properties[$field]
                            Write-Host ($field+': '+$(if ($prop) { $prop.Value } else { 'nao informado' }))
                        }
                    } else {
                        $items = @($body.data)
                        Write-Host ('Quantidade de chaves Pix retornadas: '+$items.Count)
                        foreach ($item in $items) {
                            Write-Host ('Situacao da chave Pix: '+$item.status)
                        }
                    }
                }
            } finally { $response.Dispose() }
        } finally { $request.Dispose() }
    }
} finally {
    $http.Dispose()
    $handler.Dispose()
    $key=$null
    $settings=$null
}
