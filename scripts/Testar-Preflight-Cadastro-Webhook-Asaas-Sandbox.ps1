param()
$ErrorActionPreference = 'Stop'
$target = Join-Path $PSScriptRoot 'Cadastrar-Webhook-Asaas-Sandbox.ps1'
$previousApp = $env:APPDATA
$previousLocal = $env:LOCALAPPDATA
$root = Join-Path ([IO.Path]::GetTempPath()) ('PVHSAUDE-Cadastro-Mock-' + [guid]::NewGuid().ToString('N'))
try {
    $env:APPDATA = Join-Path $root 'Roaming'
    $env:LOCALAPPDATA = Join-Path $root 'Local'
    $dir = Join-Path $env:APPDATA 'Microsoft\UserSecrets\PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418'
    $tokenDir = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\AsaasSandbox'
    [void](New-Item -ItemType Directory -Force -Path $dir)
    [void](New-Item -ItemType Directory -Force -Path $tokenDir)
    ('X' * 64) | Set-Content -LiteralPath (Join-Path $tokenDir 'webhook-receiver.token')
    $cases = @(
        @{Name='Credencial incorreta';Key='INVALIDA';Flags=$true;Data=@();HasMore=$false;Marker='Apenas API Key de Sandbox'},
        @{Name='Bloqueio financeiro ausente';Key='$aact_hmlg_MOCK';Flags=$false;Data=@();HasMore=$false;Marker='precisa estar explicitamente false'},
        @{Name='Listagem incompleta';Key='$aact_hmlg_MOCK';Flags=$true;Data=@();Marker='Listagem de webhooks incompleta'},
        @{Name='Listagem paginada';Key='$aact_hmlg_MOCK';Flags=$true;Data=@();HasMore=$true;Marker='revisar todos os webhooks existentes'},
        @{Name='Webhook ja cadastrado';Key='$aact_hmlg_MOCK';Flags=$true;Data=@(@{id='whk_mock'});HasMore=$false;Marker='revisar todos os webhooks existentes'}
    )
    $failed = 0
    foreach ($case in $cases) {
        $settings = @{'Asaas:ApiKey'=$case.Key}
        if ($case.Flags) {
            foreach ($flag in @('Asaas:SandboxWritesEnabled','Asaas:SandboxFinancialPostingEnabled','Asaas:SandboxWorkerEnabled')) { $settings[$flag]='false' }
        }
        $settings | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'secrets.json') -Encoding UTF8
        $global:fakeCase = $case
        $global:getCalls = 0
        $global:writeCalls = 0
        function global:Invoke-RestMethod {
            param($Method,$Uri,$Headers,$TimeoutSec,$Body)
            if ($Method -ne 'Get') { $global:writeCalls++; throw 'POST remoto proibido pelo teste.' }
            if ($Uri -notlike 'https://api-sandbox.asaas.com/v3/webhooks?*') { throw 'Endereco externo inesperado.' }
            $global:getCalls++
            $output = @{data=@($global:fakeCase.Data)}
            if ($global:fakeCase.ContainsKey('HasMore')) { $output.hasMore=$global:fakeCase.HasMore }
            return [pscustomobject]$output
        }
        function global:Invoke-WebRequest { throw 'Teste falhou se acessar endpoint publico.' }
        try { & $target -BaseUrl 'https://homologacao.trycloudflare.com' -EmailAlerta 'teste@example.invalid' 6>&1 3>&1 2>&1 | Out-Null; $message='SUCESSO INESPERADO' }
        catch { $message=$_.Exception.Message }
        if ($message -notlike ('*' + $case.Marker + '*') -or $global:writeCalls -ne 0) {
            Write-Host ('FAIL: '+$case.Name+' | '+$message);$failed++
        } else { Write-Host ('PASS: '+$case.Name) }
    }
    if ($failed -gt 0) { throw ($failed.ToString()+' cenario(s) falharam.') }
    Write-Host ('PASS: '+$cases.Count+' casos de preflight sem requisicao remota real ou POST.')
} finally {
    Remove-Item Function:\Invoke-RestMethod -ErrorAction SilentlyContinue
    Remove-Item Function:\Invoke-WebRequest -ErrorAction SilentlyContinue
    $env:APPDATA=$previousApp
    $env:LOCALAPPDATA=$previousLocal
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
