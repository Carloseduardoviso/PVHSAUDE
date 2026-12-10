[CmdletBinding()]
param(
    [switch]$ExigirPronto,
    [string]$ArquivoSql,
    [string]$ArquivoManifesto
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $ArquivoSql) {
    $ArquivoSql = Join-Path $repo 'docs\sql\AsaasAmbienteSegregacao-REVISAR-NAO-EXECUTAR.sql'
}
$script:pendencias = 0
function Gate([bool]$ok, [string]$descricao) {
    if ($ok) { Write-Host ('PASS: '+$descricao) }
    else { Write-Host ('PENDENTE: '+$descricao); $script:pendencias++ }
}
Write-Host 'PVHSAUDE - Preflight de pacote SQL Asaas (offline; sem execucao SQL)'
Gate (Test-Path -LiteralPath $ArquivoSql -PathType Leaf) 'SQL idempotente de revisao disponivel'
# O pacote aprovado deve coincidir byte a byte com o SQL controlado no repositorio.
# Impede substituir a migration por outra de aparencia semelhante e atualizar
# apenas o hash do manifesto. Nao substitui a revisao humana do DBA.
$arquivoReferencia = Join-Path $repo 'docs\sql\AsaasAmbienteSegregacao-REVISAR-NAO-EXECUTAR.sql'
$referenciaExiste = Test-Path -LiteralPath $arquivoReferencia -PathType Leaf
$arquivoExiste = Test-Path -LiteralPath $ArquivoSql -PathType Leaf
$referenciaIntegra = $false
if ($arquivoExiste -and $referenciaExiste) {
    $hashAtual = (Get-FileHash -LiteralPath $ArquivoSql -Algorithm SHA256).Hash
    $hashReferencia = (Get-FileHash -LiteralPath $arquivoReferencia -Algorithm SHA256).Hash
    $referenciaIntegra = [string]::Equals($hashAtual,$hashReferencia,[StringComparison]::Ordinal)
}
Gate $referenciaIntegra 'SQL identico ao artefato de referencia versionado no repositorio'
$sql = if ($arquivoExiste) {
    [IO.File]::ReadAllText($ArquivoSql)
} else { '' }
Gate ($sql -match '(?i)\bBEGIN\s+TRANSACTION\s*;' -and
      $sql -match '(?i)\bCOMMIT\s*;' -and
      $sql -match [regex]::Escape('20261210201456_AsaasAmbienteSegregacao') -and
      $sql -match [regex]::Escape('[__EFMigrationsHistory]')) 'Migration idempotente e historico EF identificados'
Gate ($sql -match 'CREATE\s+TABLE\s+\[AsaasAmbienteBanco\]' -and
      $sql -match [regex]::Escape('CK_AsaasAmbienteBanco_Ambiente') -and
      $sql -match [regex]::Escape('CK_AsaasAmbienteBanco_Identidade')) 'Tabela e constraints de ambiente e identidade presentes'
$proibidos = @('INSERT\s+INTO\s+(?:\[dbo\]\.)?\[?AsaasAmbienteBanco\]?\s*\(',
               '(?i)\bDROP\s+DATABASE\b', '(?i)\bBACKUP\s+DATABASE\b',
               '(?i)\bCREATE\s+DATABASE\b')
$temOperacaoIndevida = $false
foreach ($pattern in $proibidos) {
    if ($sql -match $pattern) { $temOperacaoIndevida = $true }
}
Gate (-not $temOperacaoIndevida) 'Pacote nao cria banco, nao gera marcador nem realiza backup falso'
Gate ($sql -match 'ALTER\s+TABLE\s+\[AsaasClienteVinculo\]' -and
      $sql -match 'ALTER\s+TABLE\s+\[AsaasCobrancaVinculo\]' -and
      $sql -match 'ALTER\s+TABLE\s+\[AsaasEventoWebhook\]' -and
      $sql -match 'ALTER\s+TABLE\s+\[AsaasBaixaFinanceira\]') 'Quatro entidades financeiras Asaas abrangidas'
# O SQL do pacote revisado deve permanecer estritamente dentro das operacoes
# esperadas. Hash e aprovacao nao substituem revisao do DBA.
$semComentarios = [regex]::Replace($sql,'(?m)^\s*--[^\r\n]*','')
$semStrings = [regex]::Replace($semComentarios,"N?'(?:''|[^'])*'","''")
$operacoes = [regex]::Matches($semStrings,
    '(?i)\b(?:ALTER\s+TABLE|CREATE\s+TABLE|DROP\s+TABLE|TRUNCATE\s+TABLE|DELETE\s+FROM|UPDATE|MERGE|EXEC(?:UTE)?|INSERT\s+INTO|CREATE\s+DATABASE|DROP\s+DATABASE|BACKUP\s+DATABASE)\b')
$alteracoesEsperadas = @('AsaasEventoWebhook','AsaasCobrancaVinculo',
    'AsaasClienteVinculo','AsaasBaixaFinanceira')
$alteracoes = @([regex]::Matches($semStrings,'(?i)\bALTER\s+TABLE\s+\[([^\]]+)\]') |
    ForEach-Object { $_.Groups[1].Value })
$alteracoesValidas = $alteracoes.Count -eq 4
foreach ($t in $alteracoesEsperadas) {
    if (@($alteracoes | Where-Object { $_ -ceq $t }).Count -ne 1) {
        $alteracoesValidas = $false
    }
}
# Os 4 comandos EXEC existentes encapsulam as 4 constraints autorizadas.
# A regex removeu o conteudo de strings: conferir cada EXEC original por whitelist.
$execReal = @([regex]::Matches($semComentarios,'(?i)\bEXEC\s*\(\s*N\x27ALTER\s+TABLE\s+\[([^\]]+)\]\s+ADD\s+CONSTRAINT\s+\[([^\]]+)\]'))
$constraints = @{
    'AsaasEventoWebhook' = 'CK_AsaasEvento_Ambiente'
    'AsaasCobrancaVinculo' = 'CK_AsaasCobranca_Ambiente'
    'AsaasClienteVinculo' = 'CK_AsaasCliente_Ambiente'
    'AsaasBaixaFinanceira' = 'CK_AsaasBaixa_Ambiente'
}
$execValidos = $execReal.Count -eq 4
foreach ($t in $constraints.Keys) {
    if (@($execReal | Where-Object {
        $_.Groups[1].Value -ceq $t -and $_.Groups[2].Value -ceq $constraints[$t]
    }).Count -ne 1) { $execValidos = $false }
}
$insertions = @([regex]::Matches($semStrings,'(?i)\bINSERT\s+INTO\s+\[([^\]]+)\]') |
    ForEach-Object { $_.Groups[1].Value })
$createTables = @([regex]::Matches($semStrings,'(?i)\bCREATE\s+TABLE\s+\[([^\]]+)\]') |
    ForEach-Object { $_.Groups[1].Value })
$operacoesAceitas = $alteracoesValidas -and $execValidos -and
    $insertions.Count -eq 1 -and $insertions[0] -ceq '__EFMigrationsHistory' -and
    $createTables.Count -eq 1 -and $createTables[0] -ceq 'AsaasAmbienteBanco' -and
    $operacoes.Count -eq 10
Gate $operacoesAceitas 'Operacoes de escrita restritas ao pacote Asaas e ao historico EF'

if ($ArquivoManifesto) {
    try {
        $manifesto = Get-Content -LiteralPath $ArquivoManifesto -Raw | ConvertFrom-Json
        Gate ($manifesto.ambiente -ceq 'Sandbox' -and
              $manifesto.bancoAprovado -eq $true -and
              $manifesto.backupVerificado -eq $true -and
              $manifesto.inventarioLegadoAprovado -eq $true -and
              $manifesto.aprovacaoDba -eq $true -and
              $manifesto.janelaAprovada -eq $true) 'Manifesto de aprovacao com todos os gates presentes'
        $nomeAlvo = [string]$manifesto.bancoDestino
        $nomeBackup = [string]$manifesto.backupBancoOrigem
        $identidadeBanco = [Guid]::Empty
        $identidadeConta = [Guid]::Empty
        $nomeSeguro = $nomeAlvo -cmatch '^[A-Za-z0-9_]{8,128}$' -and
            $nomeAlvo -match '(?i)(asaas.*(sandbox|homolog)|(sandbox|homolog).*asaas)' -and
            $nomeAlvo -notmatch '(?i)prod|principal|legacy|legado'
        Gate ($nomeSeguro -and $nomeBackup -ceq $nomeAlvo -and
              [Guid]::TryParse([string]$manifesto.databaseIdentity,[ref]$identidadeBanco) -and
              [Guid]::TryParse([string]$manifesto.accountIdentity,[ref]$identidadeConta) -and
              $identidadeBanco -ne [Guid]::Empty -and
              $identidadeConta -ne [Guid]::Empty -and
              $identidadeBanco -ne $identidadeConta) 'Banco, backup e identidades persistentes vinculados ao mesmo Sandbox'
        $backupHash = [string]$manifesto.backupSha256
        $backupData = [string]$manifesto.backupVerificadoEmUtc
        $backupOperador = [string]$manifesto.backupVerificadoPor
        $backupValido = $backupHash -cmatch '^[0-9A-Fa-f]{64}$' -and
            $backupOperador -cmatch '^[A-Za-z0-9_.-]{3,80}$' -and
            $backupData -cmatch '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$'
        Gate $backupValido 'Evidencia de backup identificada por hash, instante UTC e responsavel'
        $aprovacao = [string]$manifesto.aprovacaoId
        Gate ($aprovacao -cmatch '^[A-Za-z0-9_.-]{4,80}$') 'Aprovacao rastreavel identificada sem dados pessoais'
        $hash = (Get-FileHash -LiteralPath $ArquivoSql -Algorithm SHA256).Hash
        Gate ([string]::Equals([string]$manifesto.sqlSha256,$hash,[StringComparison]::OrdinalIgnoreCase)) 'Hash SHA256 do SQL corresponde ao manifesto'
    } catch {
        Gate $false 'Manifesto valido e aprovado'
    }
} else {
    Write-Host 'NAO VALIDADO: sem manifesto de aprovacao DBA; pacote nao esta autorizado para executar.'
    if ($ExigirPronto) { $script:pendencias++ }
}
if ($script:pendencias -gt 0) {
    Write-Host ('BLOQUEADO: '+$script:pendencias+' requisito(s) pendente(s); nada foi executado.')
    if ($ExigirPronto) { exit 2 }
} else {
    Write-Host 'PASS: verificacoes estaticas concluidas; nao executar SQL sem aprovacao operacional.'
}
