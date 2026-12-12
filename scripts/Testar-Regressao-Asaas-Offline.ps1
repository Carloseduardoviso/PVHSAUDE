[CmdletBinding()]
param([switch]$PularCompilacao)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $repo
try {
    if (-not $PularCompilacao) {
        Write-Host 'Compilando solucao Release...'
        & dotnet build 'PVHSAUDE.slnx' -c Release --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Build Release falhou.' }
    }
    $mockScripts = @('Testar-Auditoria-Webhooks-Asaas-Sandbox.ps1', 'Testar-Preflight-Cadastro-Webhook-Asaas-Sandbox.ps1')
    foreach ($name in $mockScripts) {
        Write-Host ('Executando preflight mock: ' + $name)
        & (Join-Path $PSScriptRoot $name)
        if (-not $?) { throw ('Mock falhou: ' + $name) }
    }
    $project = Join-Path $repo 'tests\Usuario.FormTests\Usuario.FormTests.csproj'
    $suites = @('--asaas','--asaas-sql','--asaas-webhook','--asaas-conciliacao','--asaas-baixa','--asaas-worker','--asaas-checkout','--asaas-checkout-publico','--asaas-disponibilidade','--asaas-meios','--asaas-checkout-sql','--asaas-parcelamento','--asaas-parcelamento-sql','--asaas-parcelamento-emissao-sql','--asaas-parcelas-ledger-sql','--asaas-parcelas-conciliacao-sql','--asaas-webhook-parcelas-ponte-sql','--asaas-webhook-parcelas-decisao-sql','--asaas-parcelas-admin-sql','--asaas-parcelas-painel-web','--asaas-parcelas-painel-sql','--asaas-checkout-parcelado-publico-sql','--asaas-parcelas-elegibilidade-sql','--asaas-parcelas-risco-carteirinha-sql','--asaas-probe','--asaas-admin-consulta','--asaas-diagnostico','--financeiro-beneficiario-sql','--asaas-segunda-via','--asaas-mensalidade-checkout')
    $total = 0
    foreach ($suite in $suites) {
        Write-Host ('Executando suite offline: ' + $suite)
        $output = @(& dotnet run --project $project -c Release --no-build -- $suite 2>&1)
        if ($LASTEXITCODE -ne 0) {
            $output | Select-Object -Last 25 | ForEach-Object { Write-Host $_ }
            throw ('Suite offline falhou: ' + $suite)
        }
        $count = @($output | Where-Object { [string]$_ -match '^PASS' }).Count
        if ($count -eq 0) { throw ('Suite sem confirmacao PASS: ' + $suite) }
        $total += $count
        Write-Host ('PASS: ' + $suite + ' (' + $count + ' verificacoes)')
    }
    Write-Host ('PASS: regressao Asaas offline. Suites=' + $suites.Count + '; verificacoes=' + $total + '; mocks=' + $mockScripts.Count)
    Write-Host 'Nenhuma chave API foi consultada por este script; nenhuma chamada real Asaas ou webhook foi feita.'
} finally { Pop-Location }
