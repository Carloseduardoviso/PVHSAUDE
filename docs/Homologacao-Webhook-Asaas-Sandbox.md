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
