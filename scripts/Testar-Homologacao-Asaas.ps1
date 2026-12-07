[CmdletBinding()]
param(
    [switch]$ValidarMigrations,
    [switch]$ExecutarTestes,
    [switch]$TestarConexaoLeitura,
    [switch]$ExigirCredenciais
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$api = Join-Path $repo 'src\Api\PVHSAUDE.Api.csproj'
$testes = Join-Path $repo 'tests\Usuario.FormTests\Usuario.FormTests.csproj'
Write-Host 'PVHSAUDE - preflight Asaas Sandbox (somente leitura)' -ForegroundColor Cyan

if (-not (Test-Path $api) -or -not (Test-Path $testes)) {
    throw 'Projeto PVHSAUDE nao localizado.'
}
[xml]$projeto = Get-Content $api -Raw
$id = @($projeto.Project.PropertyGroup | ForEach-Object { $_.UserSecretsId } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) | Select-Object -First 1
$arquivo = if ($id -and $env:APPDATA) {
    Join-Path $env:APPDATA ('Microsoft\UserSecrets\' + $id + '\secrets.json')
} else { '' }
$dados = $null
if ($arquivo -and (Test-Path $arquivo)) {
    $dados = Get-Content $arquivo -Raw | ConvertFrom-Json
}
$chaveLocal = if ($dados) {
    $direta = $dados.PSObject.Properties['Asaas:ApiKey']
    if ($direta) { $direta.Value }
    elseif ($dados.PSObject.Properties['Asaas']) { $dados.Asaas.ApiKey }
    else { $null }
} else { $null }
$chaveEfetiva = if ($env:Asaas__ApiKey) { $env:Asaas__ApiKey } else { $chaveLocal }
$temChave = -not [string]::IsNullOrWhiteSpace($chaveEfetiva)
$chaveHomologacao = $temChave -and $chaveEfetiva.StartsWith('$aact_hmlg_')
$chaveEfetiva = $null
$chaveLocal = $null
Write-Host ('Chave Asaas configurada: ' + $(if ($temChave) {'SIM'} else {'NAO'}))
Write-Host ('Credencial de homologacao identificada: ' + $(if ($chaveHomologacao) {'SIM'} else {'NAO'}))

$valoresLidos = @{}
foreach ($nome in @('Asaas:Enabled','Asaas:Environment','Asaas:SandboxWritesEnabled',
    'Asaas:SandboxWebhooksEnabled','Asaas:SandboxCheckoutEnabled',
    'Asaas:SandboxPublicCheckoutEnabled','Asaas:SandboxFinancialPostingEnabled',
    'Asaas:SandboxWorkerEnabled','Asaas:WebhookAuthToken')) {
    $variavel = $nome.Replace(':','__')
    $valorEnv = [Environment]::GetEnvironmentVariable($variavel)
    $valorSecret = if ($dados) { $prop = $dados.PSObject.Properties[$nome]
        if ($prop) { $prop.Value } else { $null } } else { $null }
    if ($nome -eq 'Asaas:WebhookAuthToken') {
        Write-Host ($nome + ' configurado: ' +
            $(if ($valorEnv -or $valorSecret) {'SIM'} else {'NAO'}))
    } elseif ($nome -eq 'Asaas:Environment') {
        $valor = if ($valorEnv) { $valorEnv } else { $valorSecret }
        Write-Host ($nome + ': ' + $(if ($valor) { $valor } else {'NAO CONFIGURADO'}))
    } else {
        $valor = if ($valorEnv) { $valorEnv } else { $valorSecret }
        $valoresLidos[$nome] = $valor
        Write-Host ($nome + ': ' + $(if ($valor -eq 'true' -or $valor -eq $true) {
            'HABILITADO'
        } else { 'desabilitado ou ausente' }))
    }
}
$dados = $null
$gatesCheckout = @('Asaas:SandboxWritesEnabled','Asaas:SandboxCheckoutEnabled',
    'Asaas:SandboxPublicCheckoutEnabled')
$habilitados = @($gatesCheckout | Where-Object {
    $nome = $_
    $envNome = $nome.Replace(':','__')
    $val = [Environment]::GetEnvironmentVariable($envNome)
    if (-not $val) { $val = $valoresLidos[$nome] }
    $val -eq 'true'
})
if (-not $chaveHomologacao) {
    Write-Host 'BLOQUEADO: checkout requer credencial exclusiva de homologacao.' -ForegroundColor Yellow
} elseif ($habilitados.Count -ne $gatesCheckout.Count) {
    Write-Host 'BLOQUEADO: checkout publico requer autorizacao explicita de tres gates Sandbox.' -ForegroundColor Yellow
} else {
    Write-Host 'Gates locais do checkout Sandbox presentes; ainda requer verificacao de API e rede.' -ForegroundColor Cyan
}
Write-Host 'ATENCAO: a API utiliza Database.MigrateAsync na inicializacao.' -ForegroundColor Yellow
Write-Host 'Nao inicializar a API apontando para o banco principal sem backup validado.'
Write-Host 'Este preflight nao inicia a API, nao cria cobrancas e nao altera o banco principal.'

Push-Location $repo
try {
    if ($ValidarMigrations) {
        Write-Host 'Validando geracao offline do SQL idempotente de migrations...'
        $antigo = [Environment]::GetEnvironmentVariable('ConnectionStrings__DefaultConnection')
        $env:ConnectionStrings__DefaultConnection =
            'Server=(localdb)\MSSQLLocalDB;Database=PVHSAUDE_ASAAS_NAO_CRIAR_' +
            [Guid]::NewGuid().ToString('N') +
            ';Integrated Security=True;TrustServerCertificate=True'
        $saida = Join-Path $env:TEMP ('pvhsaude-asaas-' + [Guid]::NewGuid().ToString('N') + '.sql')
        try {
            $paramsEf = @(
                'ef','migrations','script','--idempotent','--no-build',
                '--configuration','Release','--project',
                'src/Infra/Infra.Data/PVHSAUDE.Infra.Data.csproj',
                '--startup-project','src/Api/PVHSAUDE.Api.csproj','--output',$saida
            )
            & dotnet @paramsEf
            if ($LASTEXITCODE -ne 0 -or -not (Test-Path $saida)) {
                throw 'Falha na geracao offline das migrations.'
            }
            Write-Host 'PASS: SQL de migrations gerado offline e descartado.'
        } finally {
            if (Test-Path $saida) { Remove-Item $saida -Force }
            [Environment]::SetEnvironmentVariable('ConnectionStrings__DefaultConnection', $antigo)
        }
    }
    if ($TestarConexaoLeitura) {
        if (-not $chaveHomologacao) {
            throw 'Credencial exclusiva Sandbox ausente ou invalida: nenhuma consulta externa foi realizada.'
        }
        Write-Host 'Executando consulta GET autenticada no Sandbox (nenhuma escrita)...'
        & dotnet run --project $testes -c Release -- --asaas-probe-live
        if ($LASTEXITCODE -ne 0) { throw 'Conexao de leitura Sandbox nao validada.' }
    }
    if ($ExecutarTestes) {
        foreach ($suite in @('--asaas-probe','--asaas-worker','--asaas-checkout-publico','--asaas-checkout-sql')) {
            Write-Host ('Executando teste isolado: ' + $suite)
            & dotnet run --project $testes -c Release -- $suite
            if ($LASTEXITCODE -ne 0) { throw ('Falha no teste ' + $suite) }
        }
    }
} finally { Pop-Location }
if (-not $temChave) {
    Write-Host 'PENDENTE: configurar chave propria de conta Asaas Sandbox no armazenamento seguro.' -ForegroundColor Yellow
    if ($ExigirCredenciais) { exit 2 }
} else {
    Write-Host 'Credencial presente. Ainda exige validacao externa de leitura e homologacao real.' -ForegroundColor Green
}
