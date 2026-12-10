[CmdletBinding()]
param([switch]$ConsultarSql, [string]$ArquivoSecrets)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Data
$projeto = Join-Path $PSScriptRoot '..\src\Api\PVHSAUDE.Api.csproj'
[xml]$xml = Get-Content -LiteralPath $projeto -Raw
$id = @($xml.Project.PropertyGroup | ForEach-Object { $_.UserSecretsId } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) | Select-Object -First 1
if (-not $ArquivoSecrets) {
    $ArquivoSecrets = Join-Path $env:APPDATA ('Microsoft\UserSecrets\' + $id + '\secrets.json')
}
$settings = if (Test-Path -LiteralPath $ArquivoSecrets) {
    Get-Content -LiteralPath $ArquivoSecrets -Raw | ConvertFrom-Json
} else { $null }
function Valor([string]$nome) {
    $envName = $nome.Replace(':','__')
    $v = [Environment]::GetEnvironmentVariable($envName)
    if (-not [string]::IsNullOrEmpty($v)) { return [string]$v }
    if ($null -eq $settings) { return $null }
    $node = $settings
    $flat = $node.PSObject.Properties[$nome]
    if ($null -ne $flat) { return [string]$flat.Value }
    foreach ($part in $nome.Split(':')) {
        if ($null -eq $node -or $null -eq $node.PSObject.Properties[$part]) { return $null }
        $node = $node.PSObject.Properties[$part].Value
    }
    if ($null -eq $node) { return $null }
    return [string]$node
}
function Banco-SandboxValido([string]$nome) {
    return -not [string]::IsNullOrWhiteSpace($nome) -and
        $nome -match '(?i)(asaas.*(sandbox|homolog)|(sandbox|homolog).*asaas)' -and
        $nome -notmatch '(?i)prod|principal|legacy|legado'
}
$connection = Valor 'ConnectionStrings:DefaultConnection'
$bancoGuid = [Guid]::Empty
$contaGuid = [Guid]::Empty
$ok = (Valor 'Asaas:Environment') -ceq 'Sandbox' -and
    (Valor 'Asaas:Enabled') -eq 'true' -and
    (Valor 'Asaas:SandboxWritesEnabled') -eq 'false' -and
    (Valor 'Asaas:SandboxFinancialPostingEnabled') -eq 'false' -and
    (Valor 'Asaas:SandboxWorkerEnabled') -eq 'false' -and
    [Guid]::TryParse((Valor 'Asaas:DatabaseIdentity'),[ref]$bancoGuid) -and
    [Guid]::TryParse((Valor 'Asaas:Sandbox:AccountIdentity'),[ref]$contaGuid) -and
    $bancoGuid -ne [Guid]::Empty -and $contaGuid -ne [Guid]::Empty
try {
    $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($connection)
    $ok = $ok -and (Banco-SandboxValido $builder.InitialCatalog) -and
        $builder.AttachDBFilename.Length -eq 0
} catch { $ok = $false }
if (-not $ok) {
    Write-Host 'BLOQUEADO: banco nao e Sandbox exclusivo ou faltam identidades/flags seguras.'
    exit 2
}
Write-Host 'PASS: nome de banco Sandbox exclusivo, identidades e flags verificadas (sem revelar valores).'
if (-not $ConsultarSql) {
    Write-Host 'NAO CONSULTADO: usar -ConsultarSql somente apos aprovar o banco de homologacao.'
    exit 0
}
$sql = [System.Data.SqlClient.SqlConnection]::new($connection)
try {
    $sql.Open()
    $cmd = $sql.CreateCommand()
    $cmd.CommandTimeout = 10
    $cmd.CommandText = 'SELECT DB_NAME()'
    $nomeReal = [string]$cmd.ExecuteScalar()
    if ($nomeReal -cne $builder.InitialCatalog -or -not (Banco-SandboxValido $nomeReal)) {
        throw 'Banco real diferente do nome isolado esperado.'
    }
    $cmd.CommandText = "SELECT CASE WHEN OBJECT_ID('dbo.AsaasAmbienteBanco','U') IS NULL THEN 0 ELSE 1 END"
    if ([int]$cmd.ExecuteScalar() -ne 1) { throw 'Tabela do marcador Asaas ausente.' }
    $cmd.CommandText = 'SELECT [Id], [AmbienteAsaas], [DatabaseIdentity], [ContaAsaasIdentidade] FROM dbo.AsaasAmbienteBanco'
    $reader = $cmd.ExecuteReader()
    try {
        $match = $reader.Read() -and $reader.GetInt32(0) -eq 1 -and
            $reader.GetString(1) -ceq 'Sandbox' -and $reader.GetGuid(2) -eq $bancoGuid -and
            $reader.GetGuid(3) -eq $contaGuid -and -not $reader.Read()
    } finally { $reader.Dispose() }
    if (-not $match) { throw 'Marcador de ambiente/conta invalido ou duplicado.' }
    Write-Host 'PASS: marcador unico corresponde ao Sandbox, banco e conta.'
    $tabelas = @('AsaasClienteVinculo','AsaasCobrancaVinculo',
        'AsaasEventoWebhook','AsaasBaixaFinanceira')
    $legado = $false
    foreach ($t in $tabelas) {
        $cmd.CommandText = "SELECT OBJECT_ID('dbo.$t','U')"
        $existe = $cmd.ExecuteScalar()
        if ($existe -is [DBNull]) {
            $quantidade = -1
        } else {
            $cmd.CommandText = "SELECT COUNT_BIG(*) FROM dbo.$t"
            $quantidade = [long]$cmd.ExecuteScalar()
        }
        if ($quantidade -ne 0) { $legado = $true }
        Write-Host ('INVENTARIO: '+$t+' '+$(if($quantidade -eq 0){'vazia'} elseif($quantidade -eq -1){'ausente'}else{'contem registros; revisar origem'}))
    }
    if ($legado) { Write-Host 'BLOQUEADO: registros preexistentes ou schema incompleto exigem inventario assinado.'; exit 2 }
    Write-Host 'PASS: tabelas financeiras Asaas existentes e vazias no Sandbox isolado.'
} catch {
    Write-Host 'BLOQUEADO: auditoria SQL nao concluida; nenhuma alteracao realizada.'
    exit 2
} finally {
    $sql.Dispose()
    $settings = $null
    $connection = $null
}
