[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$verificador=Join-Path $PSScriptRoot 'Verificar-Pacote-Implantacao-Asaas-Sandbox.ps1'
$original=Join-Path $PSScriptRoot '..\docs\sql\AsaasAmbienteSegregacao-REVISAR-NAO-EXECUTAR.sql'
$root=Join-Path ([IO.Path]::GetTempPath()) ('asaas-pacote-mock-'+[guid]::NewGuid().ToString('N'))
New-Item -Path $root -ItemType Directory | Out-Null
try {
    $sql=Join-Path $root 'migration.sql'
    Copy-Item -LiteralPath $original -Destination $sql
    $hash=(Get-FileHash -LiteralPath $sql -Algorithm SHA256).Hash
    $manifesto=Join-Path $root 'manifesto.json'
    $base=@{
        ambiente='Sandbox';bancoAprovado=$true;backupVerificado=$true;
        inventarioLegadoAprovado=$true;aprovacaoDba=$true;janelaAprovada=$true;
        sqlSha256=$hash
    }
    $cases=@(
        @{nome='SQL estatico valido';override=@{};esperado=0},
        @{nome='Sem aprovacao de backup';override=@{backupVerificado=$false};esperado=2},
        @{nome='Sem aprovacao do DBA';override=@{aprovacaoDba=$false};esperado=2},
        @{nome='Sem inventario do legado';override=@{inventarioLegadoAprovado=$false};esperado=2},
        @{nome='Ambiente de producao recusado';override=@{ambiente='Production'};esperado=2},
        @{nome='Hash divergente recusado';override=@{sqlSha256='0'*64};esperado=2}
    )
    foreach($caso in $cases) {
        $dados=@{}+$base
        foreach($k in $caso.override.Keys) {$dados[$k]=$caso.override[$k]}
        $dados|ConvertTo-Json|Set-Content -LiteralPath $manifesto -Encoding UTF8
        $output=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $verificador -ArquivoSql $sql -ArquivoManifesto $manifesto -ExigirPronto 2>&1|Out-String
        if($LASTEXITCODE -ne $caso.esperado){throw ('FAIL: '+$caso.nome)}
        Write-Host ('PASS: '+$caso.nome)
    }
    $sqlExtra=[IO.File]::ReadAllText($original)+"\nINSERT INTO [AsaasAmbienteBanco] ([Id]) VALUES (1);"
    [IO.File]::WriteAllText($sql,$sqlExtra)
    $dados=@{}+$base
    $dados.sqlSha256=(Get-FileHash -LiteralPath $sql -Algorithm SHA256).Hash
    $dados|ConvertTo-Json|Set-Content -LiteralPath $manifesto -Encoding UTF8
    $output=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $verificador -ArquivoSql $sql -ArquivoManifesto $manifesto -ExigirPronto 2>&1|Out-String
    if($LASTEXITCODE -ne 2){throw 'FAIL: insert indevido aceito'}
    Write-Host 'PASS: SQL de insercao automatica de marcador rejeitado'
    Write-Host 'PASS: 7 cenarios offline. Nenhuma consulta SQL ou chamada HTTP realizada.'
} finally {Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue}
