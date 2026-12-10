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
        sqlSha256=$hash;
        bancoDestino='PVH_Asaas_Sandbox_Homolog'; backupBancoOrigem='PVH_Asaas_Sandbox_Homolog';
        databaseIdentity='c0df456a-35ea-444d-a06a-7516a452b5d9';
        accountIdentity='a7ed1548-19c0-430d-9875-16bce9ef55c6';
        backupSha256=('A'*64);backupVerificadoEmUtc='2026-12-10T12:00:00Z';
        backupVerificadoPor='DBA-Teste';aprovacaoId='ASAAS-TESTE-1234'
    }
    $cases=@(
        @{nome='SQL estatico valido';override=@{};esperado=0},
        @{nome='Sem aprovacao de backup';override=@{backupVerificado=$false};esperado=2},
        @{nome='Sem aprovacao do DBA';override=@{aprovacaoDba=$false};esperado=2},
        @{nome='Sem inventario do legado';override=@{inventarioLegadoAprovado=$false};esperado=2},
        @{nome='Ambiente de producao recusado';override=@{ambiente='Production'};esperado=2},
        @{nome='Hash divergente recusado';override=@{sqlSha256='0'*64};esperado=2},
        @{nome='Banco e backup diferentes recusados';override=@{backupBancoOrigem='Outro_Banco'};esperado=2},
        @{nome='Banco sem identificacao de homologacao recusado';override=@{bancoDestino='PVHSAUDE'};esperado=2},
        @{nome='Identidade de banco e conta iguais recusada';override=@{accountIdentity='c0df456a-35ea-444d-a06a-7516a452b5d9'};esperado=2},
        @{nome='Backup sem hash recusado';override=@{backupSha256=''};esperado=2},
        @{nome='Backup sem operador recusado';override=@{backupVerificadoPor=''};esperado=2},
        @{nome='Sem aprovacao rastreavel recusado';override=@{aprovacaoId=''};esperado=2}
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
    foreach($mutacao in @(
        @{nome='Atualizacao financeira indevida';sql='UPDATE [AsaasBaixaFinanceira] SET [Id]=1;'},
        @{nome='Exclusao financeira indevida';sql='DELETE FROM [AsaasEventoWebhook];'},
        @{nome='Criacao de tabela nao autorizada';sql='CREATE TABLE [PagamentoExtra] ([Id] int);'},
        @{nome='Truncamento indevido';sql='TRUNCATE TABLE [AsaasCobrancaVinculo];'},
        @{nome='Execucao SQL dinamico indevido';sql="EXEC(N'UPDATE [AsaasBaixaFinanceira] SET [Id]=1');"},
        @{nome='Alteracao em tabela nao autorizada';sql='ALTER TABLE [Credenciado] ADD [CampoTeste] int NULL;'}
    )) {
        [IO.File]::WriteAllText($sql,([IO.File]::ReadAllText($original)+"`n"+$mutacao.sql))
        $dados=@{}+$base
        $dados.sqlSha256=(Get-FileHash -LiteralPath $sql -Algorithm SHA256).Hash
        $dados|ConvertTo-Json|Set-Content -LiteralPath $manifesto -Encoding UTF8
        $output=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $verificador -ArquivoSql $sql -ArquivoManifesto $manifesto -ExigirPronto 2>&1|Out-String
        if($LASTEXITCODE -ne 2){throw ('FAIL: SQL inesperado aceito: '+$mutacao.nome)}
        Write-Host ('PASS: '+$mutacao.nome)
    }
    # A whitelist original pode aceitar variacoes de valores e comentarios.
    # Um novo hash no manifesto nao autoriza alterar o pacote versionado.
    foreach($mutacao in @(
        @{nome='Alteracao sutil de campo';substituir="nvarchar(16)";por="nvarchar(15)"},
        @{nome='Mudanca de valor padrao';substituir="DEFAULT N'Sandbox'";por="DEFAULT N'Production'"},
        @{nome='Operacao inserida em comentario';substituir='BEGIN TRANSACTION;';por="BEGIN TRANSACTION;`n-- ALTER TABLE [Credenciado]"},
        @{nome='Fim de linha divergente';substituir='BEGIN TRANSACTION;';por="BEGIN TRANSACTION; "}
    )) {
        $conteudo=[IO.File]::ReadAllText($original)
        if(-not $conteudo.Contains($mutacao.substituir)){throw ('Fixture nao encontrado: '+$mutacao.nome)}
        $conteudo=$conteudo.Replace($mutacao.substituir,$mutacao.por)
        [IO.File]::WriteAllText($sql,$conteudo)
        $dados=@{}+$base
        $dados.sqlSha256=(Get-FileHash -LiteralPath $sql -Algorithm SHA256).Hash
        $dados|ConvertTo-Json|Set-Content -LiteralPath $manifesto -Encoding UTF8
        $output=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $verificador -ArquivoSql $sql -ArquivoManifesto $manifesto -ExigirPronto 2>&1|Out-String
        if($LASTEXITCODE -ne 2 -or $output -notmatch 'SQL identico ao artefato') {
            throw ('FAIL: pacote nao identico foi aceito: '+$mutacao.nome)
        }
        Write-Host ('PASS: '+$mutacao.nome)
    }
    Write-Host 'PASS: 23 cenarios offline. Nenhuma consulta SQL ou chamada HTTP realizada.'
} finally {Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue}
