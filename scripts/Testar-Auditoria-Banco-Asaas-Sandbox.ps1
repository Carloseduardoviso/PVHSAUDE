[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$auditor = Join-Path $PSScriptRoot 'Auditar-Banco-Asaas-Sandbox.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('PVHSAUDE-Asaas-SQL-Audit-' + [Guid]::NewGuid().ToString('N'))
$arquivo = Join-Path $root 'mock.json'
$vars = @('Asaas__Enabled','Asaas__Environment','Asaas__DatabaseIdentity',
    'Asaas__Sandbox__AccountIdentity','Asaas__SandboxWritesEnabled',
    'Asaas__SandboxFinancialPostingEnabled','Asaas__SandboxWorkerEnabled',
    'ConnectionStrings__DefaultConnection')
$anteriores = @{}
foreach ($v in $vars) {
    $anteriores[$v] = [Environment]::GetEnvironmentVariable($v)
    [Environment]::SetEnvironmentVariable($v, $null, 'Process')
}
try {
    New-Item -ItemType Directory -Path $root | Out-Null
    $base = @{
        'Asaas:Enabled' = 'true'
        'Asaas:Environment' = 'Sandbox'
        'Asaas:DatabaseIdentity' = 'a7c96b9b-780a-4704-a657-df1b7b737b20'
        'Asaas:Sandbox:AccountIdentity' = '89b02875-2456-46c4-9cbb-45317cf3f2b0'
        'Asaas:SandboxWritesEnabled' = 'false'
        'Asaas:SandboxFinancialPostingEnabled' = 'false'
        'Asaas:SandboxWorkerEnabled' = 'false'
        'ConnectionStrings:DefaultConnection' = 'Server=(localdb)\MSSQLLocalDB;Database=PVHSAUDE_Asaas_Sandbox_Auditoria_MOCK;Integrated Security=True'
    }
    $cases = @(
        @{Name='Banco isolado reconhecido sem conectar SQL'; Override=@{}; Code=0},
        @{Name='Banco operacional geral bloqueado'; Override=@{'ConnectionStrings:DefaultConnection'='Server=(localdb)\MSSQLLocalDB;Database=PVHSAUDE;Integrated Security=True'}; Code=2},
        @{Name='Banco Production bloqueado'; Override=@{'ConnectionStrings:DefaultConnection'='Server=(localdb)\MSSQLLocalDB;Database=PVH_Asaas_Production;Integrated Security=True'}; Code=2},
        @{Name='GUID do banco ausente'; Override=@{'Asaas:DatabaseIdentity'=''}; Code=2},
        @{Name='GUID interno da conta invalido'; Override=@{'Asaas:Sandbox:AccountIdentity'='nao-guid'}; Code=2},
        @{Name='Worker ativo bloqueado'; Override=@{'Asaas:SandboxWorkerEnabled'='true'}; Code=2},
        @{Name='Ambiente Production bloqueado'; Override=@{'Asaas:Environment'='Production'}; Code=2},
        @{Name='String de conexao ausente'; Override=@{'ConnectionStrings:DefaultConnection'=''}; Code=2}
    )
    foreach ($caso in $cases) {
        $valores = @{} + $base
        foreach ($chave in $caso.Override.Keys) { $valores[$chave] = $caso.Override[$chave] }
        $valores | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $arquivo -Encoding UTF8
        $saida = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $auditor -ArquivoSecrets $arquivo 2>&1 | Out-String
        if ($LASTEXITCODE -ne $caso.Code) { throw ('FAIL: '+$caso.Name) }
        if ($saida -match 'a7c96b9b|89b02875|MSSQLLocalDB') {
            throw ('FAIL: identificador ou conexao expostos: '+$caso.Name)
        }
        Write-Host ('PASS: '+$caso.Name)
    }
    Write-Host ('PASS: '+$cases.Count+' cenarios offline sem acesso ao SQL ou rede.')
} finally {
    foreach ($v in $vars) { [Environment]::SetEnvironmentVariable($v,$anteriores[$v],'Process') }
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
