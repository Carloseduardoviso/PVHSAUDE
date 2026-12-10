[CmdletBinding()]
param(
    [switch]$ExigirPronto,
    [switch]$VerificarMarcadorSql,
    [string]$ArquivoSecrets
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\Api\PVHSAUDE.Api.csproj'
if (-not (Test-Path -LiteralPath $project)) { throw 'Projeto API nao encontrado.' }
[xml]$xml = Get-Content -LiteralPath $project -Raw
$id = @($xml.Project.PropertyGroup | ForEach-Object { $_.UserSecretsId } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) | Select-Object -First 1
if (-not $id) { throw 'UserSecretsId ausente.' }
if (-not $ArquivoSecrets) {
    $ArquivoSecrets = Join-Path $env:APPDATA ('Microsoft\UserSecrets\' + $id + '\secrets.json')
}
$settings = if (Test-Path -LiteralPath $ArquivoSecrets) {
    Get-Content -LiteralPath $ArquivoSecrets -Raw | ConvertFrom-Json
} else { $null }
function Get-Setting([string]$name) {
    $envName = $name.Replace(':', '__')
    $envValue = [Environment]::GetEnvironmentVariable($envName)
    if (-not [string]::IsNullOrEmpty($envValue)) { return [string]$envValue }
    if ($null -eq $settings) { return $null }
    $flat = $settings.PSObject.Properties[$name]
    if ($null -ne $flat) { return [string]$flat.Value }
    $node = $settings
    foreach ($part in $name.Split(':')) {
        if ($null -eq $node -or $null -eq $node.PSObject.Properties[$part]) { return $null }
        $node = $node.PSObject.Properties[$part].Value
    }
    if ($null -eq $node) { return $null }
    return [string]$node
}
$script:failures = 0
function Test-Gate([bool]$ok, [string]$descricao) {
    if ($ok) { Write-Host ('PASS: ' + $descricao) }
    else { Write-Host ('PENDENTE: ' + $descricao); $script:failures++ }
}
Write-Host 'PVHSAUDE - Prontidao Asaas Sandbox (somente leitura; sem valores secretos)'
$enabled = (Get-Setting 'Asaas:Enabled') -eq 'true'
$ambiente = Get-Setting 'Asaas:Environment'
$keyOld = Get-Setting 'Asaas:ApiKey'
$keyNew = Get-Setting 'Asaas:Sandbox:ApiKey'
$keyProd = Get-Setting 'Asaas:Production:ApiKey'
$validOld = [string]::IsNullOrEmpty($keyOld) -or $keyOld.StartsWith('$aact_hmlg_')
$validNew = [string]::IsNullOrEmpty($keyNew) -or $keyNew.StartsWith('$aact_hmlg_')
$key = if (-not [string]::IsNullOrEmpty($keyNew)) { $keyNew } else { $keyOld }
Test-Gate ($enabled -and $ambiente -ceq 'Sandbox') 'Instancia habilitada e ambiente Sandbox'
Test-Gate ($validOld -and $validNew -and -not [string]::IsNullOrEmpty($key) -and
    $key.StartsWith('$aact_hmlg_') -and
    ([string]::IsNullOrEmpty($keyOld) -or [string]::IsNullOrEmpty($keyNew) -or
        [string]::Equals($keyOld, $keyNew, [StringComparison]::Ordinal))) 'Credencial Sandbox valida e sem conflito entre slots'
Test-Gate ([string]::IsNullOrWhiteSpace($keyProd)) 'Nenhuma chave Production carregada na instancia Sandbox'
$databaseIdentity = [Guid]::Empty
$accountIdentity = [Guid]::Empty
$validDatabase = [Guid]::TryParse((Get-Setting 'Asaas:DatabaseIdentity'), [ref]$databaseIdentity) -and
    $databaseIdentity -ne [Guid]::Empty
$validAccount = [Guid]::TryParse((Get-Setting 'Asaas:Sandbox:AccountIdentity'), [ref]$accountIdentity) -and
    $accountIdentity -ne [Guid]::Empty
Test-Gate $validDatabase 'GUID de identidade do banco configurado'
Test-Gate $validAccount 'GUID interno de identidade da conta Sandbox configurado'
$remoteAccountId = Get-Setting 'Asaas:Sandbox:RemoteAccountId'
Test-Gate (-not [string]::IsNullOrWhiteSpace($remoteAccountId) -and
    $remoteAccountId -cmatch '^[a-zA-Z0-9_-]{4,150}$') 'Identificador remoto da conta Sandbox configurado para confronto com GET autenticado'
foreach ($flag in @('SandboxWritesEnabled','SandboxFinancialPostingEnabled','SandboxWorkerEnabled')) {
    Test-Gate ((Get-Setting ('Asaas:' + $flag)) -eq 'false') ($flag + ' explicitamente desabilitado')
}
$token = Get-Setting 'Asaas:WebhookAuthToken'
$tokenOk = -not [string]::IsNullOrWhiteSpace($token) -and $token.Length -ge 32 -and
    $token.Length -le 255 -and $token -notmatch '\s' -and
    -not [string]::Equals($token, $key, [StringComparison]::Ordinal)
Test-Gate $tokenOk 'Token exclusivo de webhook da API configurado (nao e API Key)'
if ($VerificarMarcadorSql) {
    $connection = Get-Setting 'ConnectionStrings:DefaultConnection'
    if (-not $enabled -or $ambiente -cne 'Sandbox' -or
        -not $validDatabase -or -not $validAccount -or [string]::IsNullOrWhiteSpace($connection)) {
        Test-Gate $false 'SQL: configuracao e identidades incompletas; consulta nao executada'
    } else {
        try {
            $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($connection)
            if ($builder.InitialCatalog -eq 'PVHSAUDE' -or
                $builder.InitialCatalog -match '(?i)prod' -or
                $builder.InitialCatalog -notmatch '(?i)asaas|sandbox|homolog') {
                throw 'Banco sem identificacao de homologacao: nenhuma conexao executada.'
            }
            $sql = [System.Data.SqlClient.SqlConnection]::new($connection)
            try {
                $sql.Open()
                $command = $sql.CreateCommand()
                $command.CommandTimeout = 10
                $command.CommandText = 'SELECT [Id], [AmbienteAsaas], [DatabaseIdentity], [ContaAsaasIdentidade] FROM [dbo].[AsaasAmbienteBanco]'
                $reader = $command.ExecuteReader()
                try {
                    $match = $reader.Read() -and $reader.GetInt32(0) -eq 1 -and
                        $reader.GetString(1) -ceq 'Sandbox' -and
                        $reader.GetGuid(2) -eq $databaseIdentity -and
                        $reader.GetGuid(3) -eq $accountIdentity -and -not $reader.Read()
                } finally { $reader.Dispose() }
                Test-Gate $match 'Marcador persistente SQL coincide com ambiente, banco e conta'
            } finally { $sql.Dispose() }
        } catch {
            Test-Gate $false 'Nao foi possivel conferir a identidade SQL somente leitura'
        }
    }
} else {
    Write-Host 'NAO VERIFICADO: marcador SQL; executar -VerificarMarcadorSql apenas no banco isolado autorizado.'
}
$keyOld = $null; $keyNew = $null; $keyProd = $null; $key = $null
$token = $null; $settings = $null; $connection = $null
if ($script:failures -gt 0) {
    Write-Host ('BLOQUEADO: ' + $script:failures + ' requisito(s) pendente(s). Sem operacoes externas.')
    if ($ExigirPronto) { exit 2 }
} else {
    Write-Host 'PASS: configuracao local sem pendencias visiveis; homologacao externa e SQL ainda exigidos.'
}
