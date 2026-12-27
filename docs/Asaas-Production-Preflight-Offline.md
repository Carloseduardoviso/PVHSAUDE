# Asaas Production avulso — preflight declarativo offline

Base isolada 9a61a5db52265889681d465a99e3b70423bf9782. Incremento de preparação,
não de ativação. Complementa Asaas-Integracao-Isolada-20261226.md (21UI).
Nenhum dado real, chave de conta, segredo, banco, host, webhook ou rede
foi consultado durante o desenvolvimento deste contrato. Nenhum deploy,
migration, alteração de flags, emissão, baixa, estorno ou operação econômica.

## Contrato

AsaasProductionOperationalPreflight.Avaliar recebe IConfiguration fornecida
pelo chamador; não abre configuração externa, ambiente, user-secrets, transporte,
conexão SQL ou arquivo. Relatório: razões codificadas fixas, ordenadas,
read-only, ConfiguracaoPreparada e Estado como CONFIGURACAO_DECLARADA_PRONTA_NO_GO
ou CONFIGURACAO_PENDENTE_NO_GO. Sem imprimir entrada, valores, servidor/banco,
conta remota, GUID, token, chave, connection string, exceções de parsing,
ou provas/digests derivados de segredos. Configuração incoerente não habilita
nada; até sucesso sintático permanece NO-GO. PodeOperar,
IdentidadeBancoVerificada, ContaRemotaVerificada, WebhookHomologado,
MigracaoOperacionalVerificada, HomologacaoIndependente e AtivacaoAutorizada
são invariavelmente false. Um chamador não deve usar esta avaliação como
aprovação de gate. Ainda não há invocação operacional do diagnóstico neste
incremento; testes chamam o método com IConfiguration em memória.

Verifica configuração declarada Production, Asaas:Enabled false explícito,
todas as nove flags Sandbox explicitamente false, RuntimeEnabled e as sete
capacidades operacionais explicitamente false, seis flags de ensaios/consulta
explicitamente false, slots legados/Sandbox de chave/token/identidade vazios,
AllowAutomaticMigrations e Database:AutoMigrateOnStartup explicitamente false.
Exige DatabaseIdentity e Production:AccountIdentity GUIDs D distintos e não-zero,
RemoteAccountId lexicalmente válido e não account_synthetic, servidor/banco
declarados e não LocalDB/banco de sistema/homologação/Sandbox/fixture descartável,
chave Production de formato estrito e não a sentinela fictícia, token Production
dedicado e distinto, sem whitespace/control e dentro do limite.

ConnectionStrings:DefaultConnection é **apenas parseada**, não aberta: tamanho
limitado, BCL e SqlConnectionStringBuilder, contagem de propriedades explícitas
e detecção de duplicação de chave/alias, inclusive delimitadores entre aspas.
Confronta DataSource e InitialCatalog exatos; recusa attach, failover partner,
user instance, SQL sa, senha ausente na autenticação SQL e combinação
IntegratedSecurity/credenciais SQL. Requer Encrypt e TrustServerCertificate
explícitos, Mandatory/Strict e TrustServerCertificate=false. Não comprova
credenciais válidas, certificado servidor, permissões SQL efetivas nem destino.
O diagnóstico é mais conservador que a configuração mínima dos antigos probes
e não substitui a revalidação transacional da identidade.

## Correção compartilhada de TLS

A execução inicial GREEN descobriu falso negativo em configuração fictícia.
Inspeção local da DLL SqlClient Windows mostrou que Encrypt=True ou Mandatory
é a opção tipada SqlConnectionEncryptOption.Mandatory, mas ToString retorna
True; Encrypt=Strict é Strict; Optional/False não são Mandatory/Strict.
Predicado textual anterior rejeitava Mandatory também no runtime.

O novo TlsSqlValido compara as opções tipadas Mandatory/Strict, exige
Encrypt/TrustServerCertificate explícitos e trust=false. AsaasProductionRuntimeScope
reusa exatamente esse predicado **somente em sua checagem de conexão operacional**.
O ramo de ensaio LocalDB permanece inalterado. Não muda gate global, flags,
identidade, segregação, capacidade, destino, locks, transações ou autoridade.
A checagem TLS não é prova de negociação/certificado real. O código de
AsaasProductionRuntimePolicy.PodeOperar e as políticas de startup/migration
permanecem intocados.

## Evidências

- RED: restore exclusivo cache local exit 0, Release build exit 1, 0 avisos,
  2 CS0246 esperados pelo tipo novo ausente; 32,41s. RAM 9240272/9215152/
  9212212 KiB, CPU 2/6/6%, zero ações concorrentes, seis workers ociosos.
- Primeiro GREEN compilou 0 avisos/erros (12,44s), falhou no primeiro check
  da preparação declarada. Diagnóstico somente reflexão do SqlClient
  local e connection string exclusivamente fictícia, sem conexão: contagem
  correta, igualdade tipada Mandatory confirmada, ToString=True. Corrigida
  a comparação tipada no preflight e RuntimeScope; regressão positiva dos
  três modos True/Mandatory/Strict e negativa Optional/False, trust=true e
  propriedades TLS ausentes. Depois 165 checks passaram, mas um CS8602 de
  nulabilidade. Corrigido apenas fail-closed explícito se parser retornar null.
- GREEN final Release -m:1, sem novo restore, node reuse/shared compilation
  desativados, exit 0, **0 avisos, 0 erros**, 7,01s. Guarda natural RAM
  9424320/9407468/9451896 KiB, CPU 0/9/8%, zero ações e zero workers
  concorrentes. Nenhum processo encerrado.
- 24 checks preflight; 45 ambientes; 7 runtime policy; 73 consulta com
  handler HTTP inteiramente fictício; 16 payload avulso. Total **165/165**
  checks aprovados, todos exit 0. Fixtures em memória, nenhuma operação SQL,
  banco descartável, conexão real, configuração publicada ou credencial.
  Os testes do preflight verificam também razões fixas, ausência de vazamento,
  dados ausentes/malformados, duplicações, aliases, destino divergente,
  segregação dos slots, flags explicitamente bloqueadas e reprodução determinista.
  Sem registro de identificação ou segredo real.

## Bloqueios de implantação separados

O escopo avulso já foi implementado/testado isoladamente até 21UI; parcelamento
Production, estorno parcial e nova cobrança da mesma origem após estorno não
são suportados, nem POST de devolução. Não confundir esses limites deliberados
com prontidão avulsa, nem anunciar suporte não comprovado. Antes de qualquer
go-live: homologação independente com conta/dados fictícios e destino controlado,
conta real aprovada, segredos provisionados localmente por responsável,
identidade SQL/remota e marcador verificados, backup restaurável, migration
operacional autorizada e rollback, destino TLS/webhook e monitoramento,
revisão independente e autorização explícita de ativação. Nenhum GO nesta versão.

Auditoria versionada somente nomes/presença: três chaves de configuração
de desenvolvimento (Jwt:SecretKey, Prometheus:Password, ActiveDirectory:Password)
estão preenchidas. Não se presume validade de valores, não foram divulgados
nem alterados; tratar remoção do versionamento, investigação de exposição e
rotação segura em janela/autorização separada, sem solicitar segredos por chat.
Não se inspecionou o ambiente publicado. O compose genérico possui bootstrap e
migrator separados do startup API; seu uso não é autorização de migration em
Production. Preservar configuração existente, preparar procedimento separado.