param([switch]$ExigirPronto, [switch]$ReceptorEmExecucao)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\Api\PVHSAUDE.Api.csproj'
if (-not (Test-Path -LiteralPath $project)) { throw 'Projeto API nao localizado.' }
$xml = [xml](Get-Content -LiteralPath $project -Raw)
$id = @($xml.Project.PropertyGroup | ForEach-Object { $_.UserSecretsId } | Where-Object { $_ }) | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($id)) { throw 'UserSecretsId nao encontrado no projeto API.' }
$secrets = Join-Path $env:APPDATA ('Microsoft\UserSecrets\' + $id + '\secrets.json')
$tokenFile = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox\webhook-receiver.token'
$webhookId = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox\webhook-homologacao-id.txt'
$receiverProject = Join-Path $PSScriptRoot '..\tests\AsaasWebhook.Homologacao\AsaasWebhook.Homologacao.csproj'
$ready = $true
if (-not (Test-Path -LiteralPath $receiverProject)) {
    Write-Warning 'Projeto do receptor isolado nao localizado.'
    $ready = $false
} else { Write-Host 'PASS: projeto do receptor isolado localizado.' }
$listener = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() |
    Where-Object { $_.Port -eq 5089 -and $_.Address.ToString() -in @('127.0.0.1','0.0.0.0','::','::1') }
if ($ReceptorEmExecucao) {
    $connections = @(Get-NetTCPConnection -LocalPort 5089 -State Listen -ErrorAction SilentlyContinue)
    $validListener = $connections.Count -eq 1 -and $connections[0].LocalAddress -eq '127.0.0.1'
    if ($validListener) {
        $owner = Get-CimInstance Win32_Process -Filter ('ProcessId=' + $connections[0].OwningProcess)
        $expectedBinary = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\tests\AsaasWebhook.Homologacao\bin\Release\net10.0\AsaasWebhook.Homologacao.exe'))
        $actualBinary = if ($owner) { [IO.Path]::GetFullPath([string]$owner.ExecutablePath) } else { '' }
        $validListener = $owner -and $actualBinary -ieq $expectedBinary -and $owner.CommandLine -match '(?:^|\s)--listen(?:\s|$)'
    }
    if ($validListener) { Write-Host 'PASS: receptor isolado verificado em 127.0.0.1:5089 (processo e caminho aprovados).' }
    else { Write-Warning 'Porta 5089 nao corresponde ao receptor isolado autorizado.'; $ready = $false }
} elseif (@($listener).Count -gt 0) {
    Write-Warning 'Porta 5089 em uso: conferir o processo antes de iniciar o receptor isolado.'
    $ready = $false
} else { Write-Host 'PASS: porta 5089 disponivel para o receptor local.' }
if (-not (Test-Path -LiteralPath $secrets)) {
    Write-Warning 'User Secrets do Asaas ausentes neste perfil.'
    $ready = $false
} else {
    $settings = Get-Content -LiteralPath $secrets -Raw | ConvertFrom-Json
    $key = $settings.PSObject.Properties['Asaas:ApiKey']
    if ($null -eq $key -or -not ([string]$key.Value).StartsWith('$aact_hmlg_')) {
        Write-Warning 'Nao foi identificada chave Asaas Sandbox valida pelo prefixo.'
        $ready = $false
    } else { Write-Host 'PASS: chave com prefixo Sandbox presente (conteudo oculto).' }
    foreach ($setting in @('Asaas:SandboxWritesEnabled','Asaas:SandboxFinancialPostingEnabled','Asaas:SandboxWorkerEnabled')) {
        $prop = $settings.PSObject.Properties[$setting]
        if ($null -ne $prop -and ([string]$prop.Value).ToLowerInvariant() -eq 'false') {
            Write-Host ('PASS: ' + $setting + '=false')
        } else {
            Write-Warning ($setting + ' nao esta explicitamente desabilitado neste perfil.')
            $ready = $false
        }
    }
}
if (Test-Path -LiteralPath $tokenFile) {
    $token = [IO.File]::ReadAllText($tokenFile).Trim()
    if ($token.Length -ge 32 -and $token.Length -le 255 -and $token -notmatch '\s') {
        Write-Host 'PASS: token local do receptor presente (conteudo oculto).'
    } else { Write-Warning 'Token do receptor com formato invalido.'; $ready = $false }
} else { Write-Warning 'Token local do receptor nao encontrado.'; $ready = $false }
if (Test-Path -LiteralPath $webhookId) { Write-Host 'INFO: ID local de webhook encontrado (conteudo oculto).' }
else { Write-Host 'INFO: ID local nao encontrado; auditoria GET pode consultar a conta inteira.' }
if ($ready) { Write-Host 'PASS: arquivos locais preparados; ainda e necessario validar API e endpoint HTTPS durante a janela autorizada.' }
else { Write-Host 'PENDENTE: pre-requisitos locais incompletos; nenhuma consulta de rede executada.' }
if ($ExigirPronto -and -not $ready) { throw 'Prontidao local nao aprovada.' }
