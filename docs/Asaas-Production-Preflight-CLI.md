# Asaas Production avulso — comando local de preparação NO-GO

Base fee602e67ea23f435beb89a591ca472b23036098. Complementa
Asaas-Production-Preflight-Offline.md e o fechamento técnico 21UI.
O comando é exclusivamente diagnóstico declarativo; nem mesmo exit 0
autoriza emissão, webhook, financeiro, migration, deploy ou operação real.

## Invocação controlada (após autorização do responsável)

Na máquina/local do operador, com a DLL da API revisada, preferir uma fonte
local de segredos **já protegida e autorizada**, sem copiá-los para chat,
argv, shell history, logs, arquivo versionado ou artefato de release.

Modo de ambiente explícito (preferível ao duplicar segredos em arquivo;
compatível com a convenção atual de configuração Asaas__...):

    dotnet PVHSAUDE.Api.dll --asaas-production-preflight-env

O operador deve provisionar as variáveis autorizadas fora deste comando, de
forma segura, antes da execução. O CLI não solicita, escreve, imprime, enumera
ou muda variáveis. Lê somente nomes exatos derivados da allowlist dos campos
do preflight (Asaas__..., Database__AutoMigrateOnStartup e
ConnectionStrings__DefaultConnection), sem usar providers de host, defaults,
appsettings ou user-secrets. Restrições/códigos do preflight anterior continuam
valendo; todas as flags operacionais devem permanecer explicitamente false.

Alternativa arquivo explícito, apenas uma fonte local existente, devidamente
protegida por ACL restrita e autorizada para leitura, sem criar cópia insegura
de segredos para usar o comando:

    dotnet PVHSAUDE.Api.dll --asaas-production-preflight-file <caminho-absoluto-json-protegido>

O apenas caminho é argumento (nunca valores confidenciais). JSON UTF-8
estrito, objeto plano com os nomes exatos de configuração por dois-pontos
da allowlist do preflight (não um appsettings completo/aninhado), valores
string, boolean ou null. Ausência continua ausência; não ocorre fallback a
ambiente, arquivo padrão ou outra fonte. Limites: arquivo até 65.536 bytes,
até 64 entradas, valor até 8.192 caracteres; nomes desconhecidos, duplicados
inclusive aliases de caixa, JSON inválido/aninhado, array e números recusados.
Somente caminho absoluto local canônico .json, recusa UNC, drive de rede
Windows, ADS, reparse/symlinks inclusive ancestrais, device/offline/diretório.
Leitura somente FileAccess.Read e FileShare.Read, comprimento preservado,
buffer descartado, sem criar/alterar arquivos de configuração. Não prova
ACL/custódia, ausência de hardlink, filesystem remoto montado ou corrida
atômica contra escritor privilegiado. Se a fonte existente não tiver formato
permitido/segurança garantida, usar o modo ambiente autorizado, não copiar
segredos em um arquivo novo. Nenhum valor, caminho ou mensagem de erro
do parser sai do CLI.

## Despacho e saída

Um argumento no namespace reservado --asaas-production-preflight é
interceptado antes de WebApplication.CreateBuilder e suas fontes de
configuração, AsaasEnvironmentPolicy/AsaasDatabaseGuard, registro de
serviços, logs do host, Database.MigrateAsync e startup. Somente as duas
formas exatas acima são válidas; variantes/argumentos extras desse
namespace recusam e retornam ao processo, sem iniciar host. O fluxo normal
da API (sem namespace reservado) não é alterado.

Um único objeto JSON em stdout, sem mensagens de startup, caminhos,
chaves, valores, IDs, credenciais ou detalhes de exceções. Motivos são
códigos fixos da política declarativa ou CLI_ARGUMENTOS_INVALIDOS,
CLI_ARQUIVO_INVALIDO, CLI_JSON_INVALIDO, CLI_ENV_INVALIDO, CLI_FALHA_INTERNA.
Estado e ConfiguracaoPreparada informam somente preparo sintático.
PodeOperar, IdentidadeBancoVerificada, ContaRemotaVerificada,
WebhookHomologado, MigracaoOperacionalVerificada, HomologacaoIndependente e
AtivacaoAutorizada permanecem false. Nenhuma autorização nova, flag,
credencial, gate, TLS ou runtime foi modificado neste incremento.
Em caso de saída indisponível o processo retorna erro, sem imprimir detalhes.

| Exit | Significado |
|---|---|
| 0 | CONFIGURACAO_DECLARADA_PRONTA_NO_GO — forma e segregação declarativa válidas; **não é GO** |
| 2 | CONFIGURACAO_PENDENTE_NO_GO — razões declarativas fixas para corrigir |
| 3 | CONFIGURACAO_PENDENTE_NO_GO — argumentos, arquivo, entrada ou erro interno inválido |

Não interpretar códigos como prova da conta, acesso SQL, TLS real,
identidade, entrega de webhook, schema operacional, migração, backup ou
autorização. Allowlists estritas devem ser revisadas se a política mudar,
não ampliadas por comportamento implícito do host.

## Evidências locais

RED: restore de cache local exit 0, build Release 33,87 s, 0 avisos e quatro
CS0103 esperados pelo dispatcher AsaasProductionPreflightCli inexistente.
Não iniciamos subprocesso antes do despacho seguro existir. Guardas
RAM 9040196/9025240/9033904 KiB, CPU 17/8/9%, zero ações concorrentes,
seis workers comprovadamente ociosos.

GREEN Release exit 0, **0 avisos/0 erros**, 12,27 s, sem novo restore,
um nó, node reuse/shared compilation desativados. 13 checks do CLI real
(subprocessos da própria DLL API), 24 preflight, 45 ambientes e 7 policy
runtime: **89/89 checks aprovados**, todos exit 0. Guarda RAM
9187672/9164976/9159528 KiB, CPU 1/2/1%, zero ações concorrentes e seis
workers ociosos. Subprocessos foram lançados em pasta temporária de
fixture com ambiente limpo e somente valores fictícios, sentinel de
startup local, sem fonte real. Arquivo pronto e vazio, env pronto/pendente,
ambiente envenenado ignorado no file mode, argumentos reservados inválidos,
relativo/ausente, JSON truncado, duplicado/case alias, chave desconhecida,
objeto aninhado, número, array, trailing comma, limite de arquivo/valor,
saída allowlist JSON sem stderr ou valores. A configuração fictícia não
mudou; subprocessos não criaram logs/configurações/artefatos na fixture,
cleanup no finally e contagem de fixtures antes/depois 0/0.

Não testamos ACL real, cert de servidor, ambiente publicado, conta
real, banco, URL webhook, nenhum pagamento ou operação. Os ensaios
usaram valores inteiramente fictícios. Nenhum build/deploy/alteração
de serviços fora da worktree, operação financeira ou alteração de gate.

## Checklist de prontidão avulsa ainda pendente

1. Confirmar escopo avulso (PIX, boleto, cartão hospedado). Parcelamento
   Production, estorno parcial, reemissão da mesma origem após estorno
   e POST de devolução permanecem fora do escopo; não anunciar suporte.
2. Tratar em autorização separada as três chaves preenchidas na config
   de desenvolvimento versionada (ver documento de preflight): remover
   exposição, avaliar histórico e rotacionar quando indicado; sem consultar
   ou divulgar valor, sem empurrar alteração que derrube serviço.
3. Operador/dono fornece conta Production aprovada, identificação
   declarada, destino SQL segregado e webhook TLS controlado, segredos
   provisionados localmente em fonte autorizada, sem envio por chat.
   Diagnóstico local autorizado (preferir env já provisionado) com
   reasons resolvidas, sem habilitar flags; ainda NO-GO.
4. Homologação independente Sandbox: autorização específica, conta e
   destino de teste controlados, três meios hospedados com dados fictícios,
   confirmação/estorno integral simulado, idempotência/lease/replay,
   HTTP 200 após commit, baixa apenas em banco descartável. Evidência
   externa não foi produzida nesta entrega.
5. Janela operacional autorizada, release e migrations comparados ao
   destino real, backup novo e restauração/rollback isolados aprovados,
   identidade de banco/marcador e privilégios mínimos verificados. Não rodar
   compose genérico, migrator ou bootstrap sem plano validado. Monitoramento,
   TLS, readiness, estratégia de rollback e revisão independente.
6. Se explicitamente autorizado, conferir conta/identidade Production
   somente por leitura controlada e contrato oficial do destino. Nenhum
   pagamento real para desenvolvimento. Avaliação separada de dados,
   disponibilidade e aprovação; somente depois revisão do NO-GO/flags e
   autorização explícita de ativação. Nesta versão o gate permanece fechado.