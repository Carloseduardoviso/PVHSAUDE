[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'Verificar-Prontidao-Asaas-Implantacao.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('PVHSAUDE-Preflight-Asaas-' + [Guid]::NewGuid().ToString('N'))
$secrets = Join-Path $root 'secrets.json'
$names = @('Asaas__Enabled','Asaas__Environment','Asaas__ApiKey','Asaas__Sandbox__ApiKey',
    'Asaas__Sandbox__RemoteAccountId',
    'Asaas__Production__ApiKey','Asaas__DatabaseIdentity','Asaas__Sandbox__AccountIdentity',
    'Asaas__SandboxWritesEnabled','Asaas__SandboxFinancialPostingEnabled',
    'Asaas__SandboxWorkerEnabled','Asaas__WebhookAuthToken',
    'ConnectionStrings__DefaultConnection')
$previous = @{}
foreach ($key in $names) {
    $previous[$key] = [Environment]::GetEnvironmentVariable($key)
    [Environment]::SetEnvironmentVariable($key, $null, 'Process')
}
try {
    $null = New-Item -ItemType Directory -Path $root -Force
    $base = @{
        'Asaas:Enabled' = 'true'
        'Asaas:Environment' = 'Sandbox'
        'Asaas:Sandbox:ApiKey' = '$aact_hmlg_MOCK_APENAS_TESTE'
        'Asaas:DatabaseIdentity' = 'b57f7c31-018e-4a11-9bcf-d9032f9f1ec1'
        'Asaas:Sandbox:AccountIdentity' = 'd1c6c8f3-a645-4d49-8260-92024dd60619'
        'Asaas:Sandbox:RemoteAccountId' = 'acc_mock_sandbox_123'
        'Asaas:SandboxWritesEnabled' = 'false'
        'Asaas:SandboxFinancialPostingEnabled' = 'false'
        'Asaas:SandboxWorkerEnabled' = 'false'
        'Asaas:WebhookAuthToken' = ('T' * 64)
    }
    $cases = @(
        @{Name='Config local completa'; Override=@{}; Expected=0; Marker='sem pendencias visiveis'},
        @{Name='Banco sem identidade'; Override=@{'Asaas:DatabaseIdentity'=''}; Expected=2; Marker='GUID de identidade do banco'},
        @{Name='ID remoto da conta ausente'; Override=@{'Asaas:Sandbox:RemoteAccountId'=''}; Expected=2; Marker='Identificador remoto da conta Sandbox'},
        @{Name='Conta com identidade nula'; Override=@{'Asaas:Sandbox:AccountIdentity'='00000000-0000-0000-0000-000000000000'}; Expected=2; Marker='GUID interno'},
        @{Name='Chave da Production misturada'; Override=@{'Asaas:Production:ApiKey'='$aact_prod_MOCK'}; Expected=2; Marker='Nenhuma chave Production'},
        @{Name='Duas chaves Sandbox conflitantes'; Override=@{'Asaas:ApiKey'='$aact_hmlg_OUTRA_MOCK'}; Expected=2; Marker='sem conflito entre slots'},
        @{Name='Webhook reaproveita API Key'; Override=@{'Asaas:WebhookAuthToken'='$aact_hmlg_MOCK_APENAS_TESTE'}; Expected=2; Marker='Token exclusivo'},
        @{Name='Worker habilitado antes do aceite'; Override=@{'Asaas:SandboxWorkerEnabled'='true'}; Expected=2; Marker='SandboxWorkerEnabled'},
        @{Name='Sem identidade SQL para consulta'; Override=@{'ConnectionStrings:DefaultConnection'=''}; Expected=2; Marker='SQL: configuracao e identidades incompletas'; Sql=$true}
    )
    foreach ($case in $cases) {
        $values = @{} + $base
        foreach ($key in $case.Override.Keys) { $values[$key] = $case.Override[$key] }
        $values | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $secrets -Encoding UTF8
        $args = @('-NoProfile','-ExecutionPolicy','Bypass','-File',$script,
            '-ArquivoSecrets',$secrets,'-ExigirPronto')
        if ($case.Sql) { $args += '-VerificarMarcadorSql' }
        $output = (& powershell.exe @args 2>&1 | Out-String)
        $exitCode = $LASTEXITCODE
        if ($exitCode -ne $case.Expected -or $output -notlike ('*' + $case.Marker + '*')) {
            throw ('FAIL: ' + $case.Name + ' (exit=' + $exitCode + ')')
        }
        if ($output -match 'aact_hmlg_MOCK|aact_prod_MOCK|d1c6c8f3|b57f7c31') {
            throw ('FAIL: valor de configuracao exposto em ' + $case.Name)
        }
        Write-Host ('PASS: ' + $case.Name)
    }
    Write-Host ('PASS: ' + $cases.Count + ' testes offline, sem HTTP, sem SQL e sem segredos em logs.')
} finally {
    foreach ($key in $names) { [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process') }
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
