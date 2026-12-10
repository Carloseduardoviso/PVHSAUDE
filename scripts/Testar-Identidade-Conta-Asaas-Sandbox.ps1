[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Asaas-IdentidadeRemota.ps1')
$conta = [pscustomobject]@{ id = 'acc_sandbox_teste_123' }
$cases = @(
    @{ Name='Identidade coincidente'; Body=$conta; Expected='acc_sandbox_teste_123'; Result=$true },
    @{ Name='Identidade divergente'; Body=$conta; Expected='acc_outra_conta'; Result=$false },
    @{ Name='Identidade ausente na configuracao'; Body=$conta; Expected=''; Result=$false },
    @{ Name='Resposta sem id'; Body=[pscustomobject]@{general='APPROVED'}; Expected='acc_sandbox_teste_123'; Result=$false },
    @{ Name='Resposta nula'; Body=$null; Expected='acc_sandbox_teste_123'; Result=$false },
    @{ Name='ID remoto vazio'; Body=[pscustomobject]@{id=''}; Expected='acc_sandbox_teste_123'; Result=$false },
    @{ Name='ID remoto nao textual'; Body=[pscustomobject]@{id=123}; Expected='123'; Result=$false },
    @{ Name='Identidade local com URL invalida'; Body=$conta; Expected='acc_sandbox_teste_123?next=evil'; Result=$false },
    @{ Name='Comparacao diferencia maiusculas'; Body=$conta; Expected='ACC_SANDBOX_TESTE_123'; Result=$false }
)
foreach ($case in $cases) {
    $actual = [bool](Test-AsaasIdentidadeRemota -Resposta $case.Body -Esperado $case.Expected)
    if ($actual -ne $case.Result) { throw ('FAIL: '+$case.Name) }
    Write-Host ('PASS: '+$case.Name)
}
Write-Host ('PASS: '+$cases.Count+' cenarios offline sem rede ou segredos.')
