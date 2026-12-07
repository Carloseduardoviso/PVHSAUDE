# Etapa 01.23 — Preparacao de receptor isolado do webhook Asaas Sandbox (05/12/2026)

- Criado projeto independente `tests/AsaasWebhook.Homologacao`: nao inicializa a API principal; porta local fixa `http://127.0.0.1:5089`; rota HTTP `POST /api/integracoes/asaas/webhook` reutiliza o controller e `AsaasWebhookInbox` existentes, com limite de 32 KiB, token no header `asaas-access-token`, rate limiter e gravacao SQL idempotente.
- Criado script `scripts/Configurar-Webhook-Asaas-Homologacao.ps1`. Gera token aleatorio separado da API Key no perfil local, com ACL restrita; nao imprime segredos. O arquivo do token nao e versionado.
- Banco LocalDB independente `PVHSAUDE_AsaasWebhook_RecepcaoIsolada_Conta02` criado e migrado exclusivamente pelo comando `--prepare-db`. A API principal e o banco principal nao foram iniciados ou migrados.
- O receptor nao inicia sem `--listen`; quando inicia, confere migrations e disponibilidade do banco sem as aplicar. Logs confirmaram que escutou apenas em 127.0.0.1:5089 e o GET /health respondeu HTTP 200 com status sandbox-only e financeiro disabled.
- O processo foi encerrado apos o teste de saude. Build Release aprovado com zero erros e avisos. O teste HTTP automatizado de entrega/reentrega com token nao foi executado: chamada de terminal bloqueada pelo cliente e enviada para revisao do usuario; nao declarar esse teste como aprovado.
- Nao foram configurados URL publica, tunnel, webhook no painel Asaas, nem token operacional na conta. Nenhuma entrega REAL do Asaas ocorreu. Sem liberacao de pagamentos, baixa financeira ou carteirinha na API principal.
- Proxima acao: homologar entrega local autenticada/reentrega, depois disponibilizar URL HTTPS de teste de forma temporaria e controlada; configurar webhook na conta Sandbox com o token local e verificar logs. Consultar https://docs.asaas.com/docs/receba-eventos-do-asaas-no-seu-endpoint-de-webhook e https://docs.asaas.com/docs/criar-novo-webhook-pela-aplicacao-web.
## Etapa 01.24 — Teste HTTP autenticado no receptor local (05/12/2026)

- Receptor temporariamente inicializado apenas em `http://127.0.0.1:5089`, banco exclusivo `PVHSAUDE_AsaasWebhook_RecepcaoIsolada_Conta02`. GET `/health` retornou 200.
- POST HTTP com token do perfil local, sem revelar a credencial, retornou 200. Reentrega da mesma mensagem retornou 200; consulta SQL confirmou **um unico evento** com mesmo `EventoId` e `ProcessadoEmUtc IS NULL` (evento ainda nao conciliado).
- POST sem token retornou HTTP 401. JSON invalido e tipo nao suportado retornaram HTTP 400. Payload de mais de 32 KiB retornou HTTP 413.
- Foram eventos **sinteticos locais**, nao entrega real do Asaas. Receptor encerrado apos os testes. Nenhuma baixa financeira, processamento de worker, ativacao de carteirinha ou chamada a API principal. Nenhuma migracao aplicada ao banco principal.
- Proxima fase: URL HTTPS de homologacao segura, tunel temporario somente apos confirmar configuracao e autorizacao, cadastrar webhook no Asaas Sandbox e verificar entrega real com token distinto da chave API. Nao habilitar producao.
## Etapa 01.25 — Túnel HTTPS temporário para webhook Sandbox (05/12/2026)

- Instalado cloudflared 2026.12.0 via winget no DESKTOP-MI73RHO; nenhum serviço persistente configurado.
- Inicializado apenas o receptor isolado em 127.0.0.1:5089 com a base LocalDB exclusiva de homologação e criado um Cloudflare Quick Tunnel temporário. URL de teste gerada: `https://airline-curriculum-inspired-nottingham.trycloudflare.com`, endpoint `/api/integracoes/asaas/webhook`.
- Verificações pela URL pública HTTPS: GET `/health` HTTP 200 (sandbox-only e financeiro disabled); POST sem token HTTP 401; POST com token local e reentrega HTTP 200/200. Consulta SQL confirmou um único evento sintético não conciliado, sem baixa financeira.
- O receptor e o túnel foram ENCERRADOS após os testes. O endereço HTTPS temporário pode não funcionar novamente e não deve ser usado como URL persistente no cadastro do Asaas.
- Adicionado `scripts/Testar-Webhook-Asaas-Https.ps1` para revalidar HTTPS, token, duplicidade e inbox SQL quando um novo túnel estiver ativo, sem publicar credenciais.
- Não foi criado webhook na conta Asaas, e não foi recebido webhook emitido pelo Asaas. Nenhuma API financeira, worker ou banco principal foi ativado. Próxima etapa: configurar novo túnel e autenticação no painel Sandbox, verificar entrega real.
- Fontes: https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/ ; https://docs.asaas.com/docs/receba-eventos-do-asaas-no-seu-endpoint-de-webhook .

## Etapa 01.26 — Preparacao de cadastro do webhook real Sandbox (05/12/2026)

- Consultado GET https://api-sandbox.asaas.com/v3/webhooks?offset=0&limit=100 com a credencial Sandbox existente em User Secrets, sem imprimir segredos. Resposta HTTP 200, zero webhooks configurados.
- Asaas exige e-mail de alerta para criar webhook. Esse e-mail nao esta configurado no projeto; por seguranca nao foi inventado nem utilizada outra conta arbitrariamente. Nao foi executado POST /v3/webhooks, portanto continua sem webhook criado e sem qualquer envio real pelo Asaas.
- Criado scripts/Cadastrar-Webhook-Asaas-Sandbox.ps1 com protecao contra uso fora do Sandbox, URL HTTPS temporaria validada, token local diferente da API Key, eventos financeiros limitados e verificacao de webhook ja existente. O script opera por padrao em PREVIEW; a criacao exige -ConfirmarCadastro e configura o webhook inicialmente enabled=false e interrupted=true.
- Em janela temporaria, novo Cloudflare Quick Tunnel forneceu https://lit-assists-lodging-colony.trycloudflare.com, validado por scripts/Testar-Webhook-Asaas-Https.ps1: health HTTP 200, sem token 401, evento sintetico e reenvio 200/200, um unico registro nao conciliado no SQL exclusivo. O receptor e o tunel foram encerrados; essa URL nao permanece valida para cadastro futuro.
- A proxima fase requer email de alerta valido do responsavel e HTTPS estavel ou tunel ativo durante todo o ensaio, cadastro inicialmente inativo, ativacao controlada e teste real de evento originado no Asaas. Desativar/remover o webhook temporario assim que o tunel for encerrado para evitar fila interrompida. Banco principal, pagamentos e worker de producao permanecem desabilitados.
- Referencias: https://docs.asaas.com/reference/criar-novo-webhook e https://docs.asaas.com/docs/criar-novo-webhook-pela-api .

## Etapa 01.27 — Preflight seguro do cadastro no Asaas Sandbox (05/12/2026)

- O script de cadastro recebeu verificacao adicional: antes de qualquer POST exige que GET /health confirme sandbox-only e financeiro disabled e que POST sem asaas-access-token devolva exatamente HTTP 401.
- Receptor isolado e Quick Tunnel HTTPS iniciados temporariamente, com URL efemera para o preflight. Executado scripts/Cadastrar-Webhook-Asaas-Sandbox.ps1 em PREVIEW com email de exemplo somente para exercitar validacoes (nao autorizado como destinatario real). API Sandbox autenticada, GET /v3/webhooks consultado, endpoint HTTPS isolado e sem token rejeitado. Preflight aprovado; sem ConfirmarCadastro, nenhuma configuracao criada na conta.
- Tunel e receptor encerrados apos teste. Nenhum webhook real configurado, nenhum evento originado no Asaas recebido e nenhuma alteracao no banco principal.
- Para continuar a criacao real ainda falta um email de alertas informado ou aprovado pelo responsavel, alem de tunel HTTPS ativo no momento do registro. Nao usar email de exemplo em producao nem cadastro real.

## Etapa 01.28 — Registro seguro e revisao de fila (05/12/2026)

- Confirmado por GET autenticado na API Asaas Sandbox que a conta continua com **zero webhooks cadastrados**. Nenhum POST de cadastro foi executado por ausencia de e-mail de alerta escolhido pelo responsavel.
- Script `scripts/Cadastrar-Webhook-Asaas-Sandbox.ps1` reforcado para persistir o ID retornado de eventual cadastro apenas em arquivo local no perfil do usuario, fora do Git. Caso a API nao retorne ID, exige verificacao remota antes de repetir qualquer POST; evita duplicacao apos falha de rede.
- Corrigida a orientacao operacional: com `enabled=false`, o Asaas nao cria nem enfileira novos eventos; essa configuracao so reserva o cadastro inativo, nao homologa entrega. Recebimento real requer ativacao consciente durante janela de teste com endpoint HTTPS ativo. Nao habilitar worker, escrita, baixas financeiras nem banco de producao.
- Teste de analise sintatica PowerShell e verificacao git diff --check aprovados. O e-mail de alertas real continua pendente; nao usar e-mail ficticio para cadastro.
- Fonte: https://central.ajuda.asaas.com/hc/pt-br/articles/55669339031835-Quais-s%C3%A3o-as-op%C3%A7%C3%B5es-de-configura%C3%A7%C3%A3o-de-um-Webhook-no-Asaas .

## Etapa 01.29 — Diagnostico seguro dos webhooks na conta Sandbox (05/12/2026)

- Criado `scripts/Diagnosticar-Webhooks-Asaas-Sandbox.ps1` em modo estritamente leitura, restrito a chave `$aact_hmlg_` do Asaas Sandbox em User Secrets. Consulta paginada `GET /v3/webhooks` e exibe somente ID, estado, host e alerta de uso de Quick Tunnel temporario; nunca imprime API Key, token de webhook, e-mail ou dados financeiros.
- Havendo ID registrado localmente em `%LOCALAPPDATA%/PVHSAUDE/AsaasSandbox/webhook-homologacao-id.txt`, compara com cadastro remoto e alerta se nao encontrado; nao realiza POST, PUT ou DELETE.
- Validacao: parser PowerShell aprovado; script executado com sucesso e confirmou **0 webhooks na conta Sandbox**. Receptor local inativo. Nenhum evento originado no Asaas recebido.
- Cadastro real continua aguardando email autorizado de alertas e URL HTTPS ativa durante ensaio; nenhuma operacao financeira ou alteracao ao banco principal.

## Etapa 01.30 — Auditoria de ativacao e desligamento seguro (07/12/2026)

- A maquina principal DESKTOP-MI73RHO estava offline no Desktop Commander. A copia alternativa em 080001325ADPLAN estava na revisao 1483cd0 e possuia alteracoes locais nao relacionadas; foi preservada integralmente. Criado worktree separado sob o diretorio TEMP, baseado no origin/main 9956161, sem alterar o checkout antigo.
- Criado `scripts/Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1` somente GET, usando chave Sandbox protegida e ID do webhook em arquivo local. Ele compara ID com cadastro remoto, informa enabled/interrupted e host sem revelar token, chave ou email. Alerta quando webhook ativo aponta para Quick Tunnel efemero. Com `-ExigirInativo`, falha se o cadastro remoto estiver ativo, apoiando conferencias antes do encerramento do tunel.
- Teste de sintaxe PowerShell aprovado. O script nao foi executado contra o Asaas, porque a maquina alternativa nao possui o ID local do webhook nem os segredos do perfil original. Isso e intencional: nao copiar credenciais entre maquinas.
- O cadastro real segue pendente do email autorizado, HTTPS ativo e janela supervisionada. Nao foi ativado webhook, nem efetuada baixa financeira, nem alterado banco principal ou producao.
- Para concluir a homologacao real: cadastrar webhook Sandbox com email autorizado e URL ativa, conferir estado no painel, ativar somente durante ensaio, verificar entrega do Asaas na inbox SQL isolada, desativar no painel, rodar a auditoria com `-ExigirInativo` e so entao encerrar o tunel.

## Etapa 01.31 — Auditoria GET sem identificador local (07/12/2026)

- O script `scripts/Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1` agora pode auditar todos os webhooks da conta Sandbox quando o ID local nao existe. Quando ha ID, continua exigindo correspondencia exata antes de verificar o cadastro correspondente.
- O parametro `-ExigirInativo` falha se houver webhook ativo no escopo examinado. A saida restringe-se a ID, flags de estado e host, sem expor API Key, tokens, e-mail ou dados financeiros. Nao executa alteracoes remotas.
- Sintaxe PowerShell e `git diff --check` aprovados. Este computador `080001325ADPLAN` nao possui o arquivo de User Secrets do Asaas nem ID de webhook; portanto, nao foi feita consulta autenticada a API Sandbox e nao e possivel atestar o estado atual da conta a partir desta maquina.
- A copia principal do projeto neste computador continua com alteracoes locais nao relacionadas, preservadas. A etapa foi realizada no worktree isolado, a partir da revisao remota mais recente.
- Ainda pendente: executar a auditoria GET em ambiente com credenciais Sandbox autorizadas, cadastrar webhook com email aprovado e HTTPS ativo, testar entrega real em receptor isolado e desativar no fim. Banco principal, worker e operacoes financeiras permanecem fora do escopo.

## Etapa 01.32 — Bloqueio global e diagnostico de filas (07/12/2026)

- A auditoria `scripts/Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1` confere a correspondencia do ID local quando presente, mas analisa **todos** os webhooks da conta antes de autorizar o encerramento com `-ExigirInativo`. Um cadastro ativo fora do ID local bloqueia a aprovacao.
- O resultado diferencia webhooks `enabled` de filas `interrupted`, mostra os totais globais e alerta sobre filas interrompidas sem tentar reativa-las. A ausencia de webhooks ativos nao significa que o historico de entregas ou as filas estejam resolvidos; revisar o painel do Asaas.
- Verificacoes de sintaxe PowerShell e `git diff --check` aprovadas. Sem teste autenticado remoto nesta maquina por ausencia de User Secrets Sandbox; portanto, o estado real da conta nao foi confirmado nesta etapa.
- Nenhum POST, PUT, DELETE, ativacao de webhook, baixa financeira, alteracao no banco principal ou uso de credenciais de outra maquina. Checkout principal e alteracoes locais preservados.
- Proxima etapa operacional: executar GET autenticado no computador autorizado com a chave Sandbox, aprovar email de alerta e endpoint HTTPS estavel, realizar homologacao real controlada e desativar o webhook antes de encerrar o tunel.

## Etapa 01.33 — Auditoria fail-closed para respostas parciais (07/12/2026)

- A auditoria de encerramento agora recusa resposta sem `data` ou `hasMore`, marcador `hasMore` nao booleano e pagina vazia que a API sinalize como ainda paginada. Nesses casos nao aprova encerramento por ausencia aparente de webhooks.
- Cada webhook precisa apresentar `id`, `url`, `enabled` e `interrupted` com estados booleanos validos. Resposta incompleta interrompe a auditoria em vez de presumir desativacao.
- Verificacao de sintaxe PowerShell e `git diff --check` aprovadas. Sem consulta real ao Asaas nesta maquina pela ausencia de credenciais autorizadas; execucao autenticada continua pendente.
- A main foi sincronizada anteriormente; mudancas desta etapa se limitam ao script e a documentacao. Arquivos gerados pelo Graphify mantidos intactos. Nenhum pagamento, worker, webhooks remotos ou banco principal alterados.

## Etapa 01.34 — Testes isolados da auditoria de encerramento (07/12/2026)

- Criado `scripts/Testar-Auditoria-Webhooks-Asaas-Sandbox.ps1` para executar a auditoria original em ambiente temporario com User Secrets ficticios e `Invoke-RestMethod` substituido por mock local, sem chamadas externas.
- A suite cobre 9 cenarios: conta vazia, webhook inativo, ativo em outro cadastro, pagina vazia inconsistente, marcador ausente, marcador invalido, estado `enabled` ausente, estado `interrupted` ausente e cadastro ativo na segunda pagina.
- Os 9 cenarios passaram em PowerShell 5.1. O teste nao consulta a API Asaas; o estado real da conta Sandbox continua sem confirmacao neste computador.
- Nenhum webhook real foi criado ou alterado, e o banco principal, pagamentos, worker e producao permaneceram intocados. Arquivos gerados pelo Graphify foram preservados fora deste commit.

## Etapa 01.35 — Ampliacao dos testes isolados de encerramento seguro (07/12/2026)

- A suite `scripts/Testar-Auditoria-Webhooks-Asaas-Sandbox.ps1` foi ampliada de 9 para 14 cenarios simulados, preservando execucao sem rede e chave ficticia temporaria.
- Novos casos: webhook inativo com fila interrompida (contabilizacao sem reativacao), `enabled` como texto, URL ausente, ID ausente e falha de rede simulada.
- Resultado: **14/14 cenarios passaram** em PowerShell 5.1, sem consultas reais ao Asaas. O teste autenticado com credenciais autorizadas continua pendente neste computador.
- Nenhuma alteracao remota de webhook, operacao financeira, worker ou banco principal. Arquivos Graphify locais preservados.

## Etapa 01.36 — Diagnostico local de prontidao sem expor credenciais (07/12/2026)

- `scripts/Configurar-Chave-Asaas-Sandbox.ps1` passou a localizar o projeto API relativamente ao proprio script, sem depender do caminho do perfil de outro computador. Continua exigindo entrada interativa protegida e configurando escritas, baixas financeiras e worker como desabilitados.
- Criado `scripts/Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1` somente leitura: descobre o UserSecretsId no csproj, verifica presenca/prefixo da chave Sandbox e bloqueios financeiros, valida formato do token do receptor e informa a presenca do ID local. Nunca imprime segredos e nao chama a rede. `-ExigirPronto` falha quando faltam pre-requisitos.
- A validacao executada na maquina 080001325ADPLAN encontrou User Secrets e token do receptor ausentes, com ID local ausente; portanto **nao houve autenticacao real nem homologacao de entrega Asaas nesta etapa**.
- Sintaxe PowerShell e `git diff --check` aprovados. Graphify local preservado e nenhuma modificacao em producao, banco principal, cobrancas ou webhooks remotos.

## Etapa 01.37 — Preflight do receptor isolado antes da homologacao (07/12/2026)

- `scripts/Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1` agora verifica a existencia do projeto do receptor isolado e se a porta 5089 esta disponivel, sem iniciar processo ou alterar banco.
- Build Release de `tests/AsaasWebhook.Homologacao/AsaasWebhook.Homologacao.csproj` aprovado: 0 erros, 0 avisos. `-ExigirPronto` testado e bloqueou corretamente o ambiente incompleto.
- No computador 080001325ADPLAN a porta 5089 esta livre e o projeto existe, mas continuam faltando User Secrets do Asaas Sandbox e token local do receptor. Nao houve autenticacao real, nem recebimento de evento remoto.
- Sem criacao de cobrancas, alteracao de webhooks remotos, execucao de worker ou banco principal. Arquivos Graphify locais preservados e nao incluidos no commit.

## Etapa 01.38 — Homologacao local isolada no computador alternativo (07/12/2026)

- No computador 080001325ADPLAN, com User Secrets Asaas Sandbox ainda ausentes, foi gerado token exclusivo do receptor com ACL local protegida por `scripts/Configurar-Webhook-Asaas-Homologacao.ps1 -PrepararBanco`. Criado e migrado SOMENTE o LocalDB `PVHSAUDE_AsaasWebhook_RecepcaoIsolada_Conta02` (47 migrations), inicialmente com inbox vazia.
- Confirmado que o receptor permanece DESLIGADO por padrao; iniciou temporariamente apenas em `http://127.0.0.1:5089`. GET `/health` confirmou `sandbox-only` e `financeiro=disabled`.
- Evento inteiramente sintetico local: POST sem token retornou HTTP 401; envio com token e reentrega retornaram HTTP 200/200. SQL isolado confirmou exatamente um registro `AsaasEventoWebhook` com `ProcessadoEmUtc IS NULL`, sem baixa financeira.
- Receptor ENCERRADO e porta 5089 livre apos a verificacao. Nenhum tunel HTTPS, webhook remoto cadastrado ou chamada autenticada ao Asaas foi utilizado. API principal, worker, banco principal, cobrancas e producao nao foram acionados.
- A etapa real continua pendente de chave Asaas Sandbox autorizada neste perfil, email de alerta autorizado e endpoint HTTPS valido durante janela supervisionada. O arquivo local de token nao deve ser compartilhado nem versionado. Arquivos Graphify preservados.

## Etapa 01.39 — Preflight defensivo do cadastro de webhook Sandbox (07/12/2026)

- `scripts/Cadastrar-Webhook-Asaas-Sandbox.ps1` agora valida a presenca da chave e exige `Asaas:SandboxWritesEnabled`, `Asaas:SandboxFinancialPostingEnabled` e `Asaas:SandboxWorkerEnabled` explicitamente `false` antes da consulta de cadastro.
- A resposta GET da listagem deve conter `data` e `hasMore` booleano; respostas incompletas, contas com webhooks existentes ou com paginas adicionais bloqueiam o cadastro preventivamente. Nenhum POST remoto automatico e repetido.
- Criado `scripts/Testar-Preflight-Cadastro-Webhook-Asaas-Sandbox.ps1` com 5 testes inteiramente simulados: chave invalida, bloqueios financeiros ausentes, listagem incompleta, paginacao e webhook preexistente. Todos passaram sem requisicao remota, POST ou dados reais.
- Os 14 testes anteriores da auditoria tambem passaram. Validacoes de sintaxe PowerShell e `git diff --check` aprovadas.
- Neste computador nao ha User Secrets Asaas Sandbox nem email de alerta autorizado ou tunel HTTPS ativo; por isso nenhum webhook remoto foi cadastrado, ativado ou testado com evento real. Receptor permanece desligado, Graphify local preservado e financeiro real desabilitado.

## Etapa 01.40 — Checklist de janela supervisionada do Asaas Sandbox (07/12/2026)

- Criado `scripts/Verificar-Janela-Webhook-Asaas-Sandbox.ps1`: exige preflight local aprovado, presenca de `cloudflared`, URL temporaria HTTPS no formato permitido e e-mail de alerta com formato valido. O script nao acessa a rede, nao inicia receptor ou tunel, nao altera webhooks e nao exibe segredos.
- `-ExigirPronto` interrompe a execucao quando qualquer requisito local estiver ausente. Mesmo com URL e email de exemplo sintaticamente validos, a janela foi recusada por nao haver User Secrets Asaas Sandbox e `cloudflared` neste computador.
- Parser PowerShell e `git diff --check` aprovados. Estado confirmado: receptor desligado, token local protegido, porta 5089 livre; nenhuma criacao/ativacao de webhook ou operacao financeira foi efetuada.
- Para homologacao externa: configurar chave Sandbox autorizada no perfil correto, aprovar email de alerta, dispor de tunel HTTPS valido e ativo, executar preflight, validar endpoint e acompanhar ativacao/desativacao no painel. A verificacao de formato so valida sintaxe, nao prova autorizacao do email nem conectividade HTTPS.
- Alteracoes locais geradas pelo Graphify preservadas fora do commit.

## Etapa 01.41 — Encerramento conservador com filas interrompidas (07/12/2026)

- `scripts/Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1` continua sendo somente GET e agora exige que **nenhum webhook esteja habilitado e nenhuma fila esteja marcada como `interrupted`** para emitir a aprovacao automatica do modo `-ExigirInativo`. Uma fila interrompida exige revisao manual no painel Asaas, mesmo quando o webhook estiver inativo; nenhum desbloqueio ou reativacao automatica e executado.
- O teste simulado correspondente em `scripts/Testar-Auditoria-Webhooks-Asaas-Sandbox.ps1` foi atualizado para confirmar que uma fila interrompida bloqueia `-ExigirInativo`.
- Resultado dos testes locais: 14/14 cenarios de auditoria e 5/5 casos de preflight de cadastro aprovados; parser PowerShell e `git diff --check` aprovados. Nenhuma chamada externa foi feita por esses testes.
- Nesta maquina 080001325ADPLAN continuam ausentes as credenciais Asaas Sandbox e o `cloudflared`; nao houve homologacao real, ativacao/desativacao de webhook remoto, escrita financeira ou alteracao no banco principal.
- O historico de entregas e possiveis falhas continua exigindo revisao humana no painel, mesmo quando a auditoria retorna PASS. Graphify local preservado fora do commit.
