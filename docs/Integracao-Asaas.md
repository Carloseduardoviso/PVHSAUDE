# Integracao futura de pagamentos - Asaas

Estado atual: integração de pagamentos desabilitada. Existe cliente HTTP de consulta somente leitura em Sandbox, sem chave configurada, sem criacao de cobrancas, sem webhook publico e sem movimentacao real.
O registro manual de pagamentos permanece independente.

## Requisitos antes de habilitar
- Confirmar contrato atual da API Asaas e autenticar apenas em Sandbox inicialmente.
- Guardar chaves e segredo de webhook fora do Git, em configuracao protegida.
- Persistir vinculo unico entre cliente externo, mensalidade e cobranca externa.
- Implementar outbox e reconciliacao para evitar duplicidade em falhas de rede.
- Validar autenticidade do webhook, deduplicar eventos e conferir valor, moeda e referencia.
- Confirmar estado da cobranca no provedor antes de registrar baixa.
- Reutilizar regras financeiras e transacoes locais; nunca alterar status cadastral diretamente.
- Tratar estornos, pagamentos parciais, divergencias e eventos fora de ordem.
- Homologar PIX, boleto e cartao sem armazenar dados de cartao.
- Exigir autorizacao explicita para ativacao em producao.

A interface IProvedorCobrancaExterna e o adaptador desabilitado nao realizam chamadas externas.

## Etapa 01.01 — Auditoria e cliente de consulta Sandbox (05/12/2026)

- O financeiro existente possui `IProvedorCobrancaExterna`; `ProvedorCobrancaDesabilitado` continua como implementação ativa. Nenhum fluxo de pagamento atual chama o Asaas.
- Criado `AsaasSandboxConsultaClient` na API, registrado via HttpClient, somente para `GET /v3/payments/{id}`. Não cria clientes ou cobranças, não registra baixas e não recebe webhooks.
- Proteções: desabilitado por padrão; exige `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`, `Asaas:ApiKey` preenchido, URL fixa `https://api-sandbox.asaas.com/v3/`, HTTPS, identificador validado, headers oficiais `access_token` e `User-Agent`.
- As configurações são fornecidas por user-secrets, variáveis de ambiente ou um cofre de segredos; **nunca adicionar credenciais ao Git**. Exemplo de nomes: `Asaas__Enabled`, `Asaas__Environment`, `Asaas__ApiKey`. Não habilitar antes de configurar a conta Sandbox.
- Para testar sem rede e sem credenciais: `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas` (HttpMessageHandler simulado).
- Documentação oficial consultada: https://docs.asaas.com/docs/sandbox ; https://docs.asaas.com/docs/autentica%C3%A7%C3%A3o-1 ; https://docs.asaas.com/docs/receba-eventos-do-asaas-no-seu-endpoint-de-webhook ; https://docs.asaas.com/docs/retries-and-idempotency

### Pendências obrigatórias antes da primeira cobrança

1. Persistir cliente externo, cobrança externa e `SolicitacaoId` com índices únicos no banco; impedir duplicidade por concorrência e falha de rede.
2. Persistir outbox de cobranças e reconciliar pelo `externalReference` antes de repetir uma criação. Um timeout pode ocorrer mesmo depois de a cobrança ter sido criada.
3. Implementar webhook com segredo próprio (`asaas-access-token`, diferente da API key), tabela de eventos com `id` único, confirmação de estado no Asaas e processamento transacional/idempotente.
4. Definir responsável financeiro por contrato e dependentes, regras de mensal/trimestral/anual e vínculo com mensalidade antes de ativar Pix/boleto/cartão.
5. Homologar todo o fluxo no Sandbox; para produção é necessária liberação expressa, credencial separada, backup e aprovação.

## Etapa 01.02 - Estrutura persistente para integracao (05/12/2026)

- Criadas entidades `AsaasClienteVinculo` (responsavel financeiro), `AsaasCobrancaVinculo` (intencao persistente de cobranca) e `AsaasEventoWebhook` (deduplicacao futura de eventos).
- Criados mapeamentos SQL Server com chaves estrangeiras RESTRICT, indices unicos por cliente, solicitacao, mensalidade, intencao e cobranca externa. Eventos usam `EventoId` como chave primaria.
- `ReferenciaExterna` e deterministica por `SolicitacaoId` (`pvh-` + GUID sem separadores), permitindo buscar/reconciliar uma operacao antes de tentar repeti-la.
- Estado `ReconciliacaoPendente` representa resultado incerto, como timeout apos possivel criacao no Asaas. Nenhuma chamada de criacao de cobrancas foi habilitada.
- Migration criada: `20261205154924_IntegracaoAsaasEstrutura`, contendo somente as 3 novas tabelas e seus indices/constraints. **Migration NAO aplicada a nenhum banco**, especialmente nao aplicada em producao.
- Validacoes locais: `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas` aprovou 25 verificacoes; `dotnet build PVHSAUDE.slnx -c Release --no-restore -v quiet` concluiu sem erros e avisos. Testes de modelo EF nao conectam ao banco.
- A conta Asaas apresentada pelo responsavel e de producao. A plataforma exige **conta e chave separadas no Sandbox** para teste (https://sandbox.asaas.com/). Nenhuma credencial foi coletada.
- **Pendente antes de liberar cobrancas**: servico de criacao de clientes e cobrancas, outbox transacional, reconciliacao automatica, webhook autenticado com confirmacao de status e baixa financeira idempotente, testes SQL integrados com migrations em banco isolado, e aprovacao operacional.

## Etapa 01.03 — Cliente de operações Sandbox (05/12/2026)

- Implementado `AsaasSandboxOperacoesClient` para localizar cliente (`GET /v3/customers?externalReference=...`), localizar cobrança (`GET /v3/payments?externalReference=...`), cadastrar cliente (`POST /v3/customers`) e criar cobrança (`POST /v3/payments`). Referências são determinísticas e verificadas na resposta. Operações consultadas retornam IDs e situação, mas **não registram baixas financeiras**.
- Escritas exigem as condições `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`, `Asaas:SandboxWritesEnabled=true` e uma chave Sandbox válida em configuração protegida. A flag `Asaas:SandboxWritesEnabled` não foi adicionada a `appsettings`; portanto, permanece desativada por padrão. A configuração Production é rejeitada.
- As requisições usam host HTTPS fixo `api-sandbox.asaas.com`, timeout de 20 segundos, redirecionamento HTTP desabilitado, headers `access_token` e `User-Agent`; os identificadores e as entradas são validados antes do envio.
- O cliente de escrita **não possui endpoint público, comando de inicialização nem worker**, e nenhum fluxo de solicitação de carteirinha ou mensalidade chama o serviço nesta etapa. A integração está segura por padrão, sem disparar cobranças externas.
- Nunca executar `CriarClienteAsync` ou `CriarCobrancaAsync` diretamente de um controlador. O próximo passo é implementar um dispatcher transacional com reserva exclusiva persistida antes de qualquer POST, estado de envio, outbox e reconciliação obrigatória de timeouts. Não repetir POST automaticamente: `externalReference` ajuda na busca, mas não garante idempotência por si só.
- Testes locais de `--asaas` utilizam `HttpMessageHandler` simulado, sem rede nem credenciais reais; cobrem as operações, filtros, opt-in separado, respostas inválidas, duplicidades e bloqueio da recriação de cobranças inconclusivas.
- Documentação consultada: https://docs.asaas.com/docs/guia-de-cobrancas ; https://docs.asaas.com/docs/retries-e-idempot%C3%AAncia ; https://docs.asaas.com/reference/listar-cobrancas ; https://docs.asaas.com/reference/listar-clientes ; https://docs.asaas.com/reference/criar-nova-cobranca .
- **Ainda pendente:** aplicar migration em banco de homologação após revisão; implementar dispatcher/outbox, reconciliador, autenticação de webhooks, baixa financeira e aprovação dos testes de ponta a ponta no Sandbox. Nenhuma chave foi coletada nem cobrança criada nesta etapa.

## Etapa 01.04 — Reserva SQL transacional e orquestração protegida (05/12/2026)

- Implementado `AsaasCobrancaReservaStore`: reserva a solicitação financeira em `AsaasCobrancaVinculo`, com lock transacional do SQL Server (`sp_getapplock`) por origem e por solicitação; assegura consistência entre tentativas concorrentes e os índices únicos já criados.
- Antes de reservar, valida mensalidade/contrato ativos, vencimento correto, saldo financeiro após pagamentos não estornados; para solicitação de carteirinha, exige status `AguardandoPagamento` e valor total exato.
- O primeiro processamento salva **`ReconciliacaoPendente` em transação confirmada ANTES** de qualquer HTTP externo. Reentrada não executa novo POST: consulta o Asaas pelo `externalReference` e só vincula se valor e pagador corresponderem. Resultado inconclusivo continua pendente de conciliação manual; nenhuma baixa local é gerada.
- Implementado `AsaasCobrancaOrquestrador` como serviço interno sem rota, worker ou agendamento: exige as flags explícitas de Sandbox e credencial válida *antes* de modificar o estado. Só a primeira execução pode enviar um POST. Erros de rede permanecem inconclusivos, sem novas cobranças.
- Integração limitada ao **Sandbox**, escrita desabilitada por padrão; não há credenciais reais nos arquivos nem chamadas externas em produção.
- Criado teste `--asaas-sql` com SQL Server LocalDB **em banco temporário identificado por GUID**. Ele aplica migrations nesse banco isolado, valida dois workers concorrentes, correspondência de valor e vencimento, transição durável, retorno ao vínculo e repetição sem POST, e remove o banco após o teste. O banco principal `PVHSAUDE` não é acessado.
- `--asaas` continua com testes HTTP simulados. Os testes de SQL verificam isolamento transacional real, sem chamadas externas.
- **Pendente para uso pelas telas:** autorização por contrato/titular, vínculo de clientes pagadores, agendamento de processamento/reconciliador, testes de respostas inconclusivas após escrita e eventuais falhas de persistência, webhook autenticado, confirmação e baixa idempotente, e homologação Asaas Sandbox com chave própria. Não publicar pagamentos reais nesta etapa.

## Etapa 01.05 — Recebimento autenticado de webhooks Sandbox (05/12/2026)

- Criado `POST /api/integracoes/asaas/webhook` com protecao de taxa, limite de corpo de 32 KiB mesmo em requisições sem Content-Length, limite de profundidade JSON e token `asaas-access-token` verificado por comparacao de hash em tempo constante.
- Exige `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`, `Asaas:SandboxWebhooksEnabled=true` e `Asaas:WebhookAuthToken` com 32–255 caracteres sem espacos. O token de webhook deve ser **diferente** da chave de API. Todas as flags estao desligadas por padrao e credenciais nao devem ser gravadas no Git.
- Implementado `AsaasWebhookInbox`: valida eventos `PAYMENT_*`, identifica `payment.id` e persiste `AsaasEventoWebhook` com chave primaria unica `EventoId`. Duplicatas SQL (inclusive concorrentes) retornam HTTP 200 sem criar outro registro; erros invalidos retornam 400; autenticação ausente/incorreta retorna 401.
- O endpoint **nao registra pagamento, nao atualiza mensalidade, nao altera carteirinha e nao habilita pagamentos**; um worker separado devera reconciliar o evento contra a consulta autenticada do Asaas antes de qualquer baixa financeira.
- Teste `--asaas-webhook` em banco SQL Server LocalDB temporario por GUID passou verificacoes de token, limites HTTP, JSON, duplicatas, concorrencia e isolamento dos registros. Banco temporario eliminado ao final.
- Documentacao oficial: https://docs.asaas.com/docs/receba-eventos-do-asaas-no-seu-endpoint-de-webhook e https://docs.asaas.com/docs/eventos-de-webhooks .
- **Pendente:** worker conciliador idempotente, consulta do status/valor/pagador no Asaas, tratamento de estorno e cancelamento, baixas financeiras e teste com Sandbox real antes de configurar o endpoint no painel Asaas.

## Etapa 01.06 — Conciliação independente dos eventos recebidos (05/12/2026)

- Implementado `AsaasWebhookConciliador` no backend para validar eventos já armazenados na inbox contra uma consulta autenticada ao **Asaas Sandbox**. Não há rota pública ou worker automático associado.
- A conciliação exige configuração `Asaas:Enabled=true`, `Environment=Sandbox`, `SandboxWebhooksEnabled=true` e chave protegida. Verifica identificador da cobrança, referência externa persistida, valor total exato e vínculo do cliente Asaas ao titular ou à solicitação de carteirinha.
- Utiliza `sp_getapplock` por identificador do evento no SQL Server e marca `ProcessadoEmUtc` uma única vez. Eventos desconhecidos ou divergentes permanecem pendentes, sem baixa financeira. A consulta remota não interpreta dados do webhook como pagamento confirmado.
- **Importante:** o registro `ProcessadoEmUtc` nesta etapa significa **evento conciliado**, não mensalidade paga. O sistema não registra `Pagamento`, não marca `IntencaoVenda` como paga, não ativa carteirinha e não envia notificações. A baixa automática com um registro financeiro auditável e controle de estornos será implementada separadamente.
- Testes `--asaas-conciliacao` executados com SQL Server LocalDB em banco temporário e respostas HTTP simuladas: configuração desligada, cobrança inexistente, valor, cliente e identificador divergentes, conciliação válida e reentrada idempotente. Todas as verificações passaram, sem modificar o banco principal ou chamar a API real.
- Testes anteriores `--asaas` e `--asaas-webhook` e compilação completa da solução aprovados. Ambiente de produção permanece desativado para cobranças.

## Etapa 01.07 — Livro de baixas e estornos Asaas Sandbox (05/12/2026)

- Criados `AsaasBaixaFinanceira`, configuração EF Core e migration `20261205175327_IntegracaoAsaasBaixaFinanceira`. A migration **não foi aplicada ao banco principal**, apenas ao banco descartável dos testes.
- Cada cobrança Asaas possui no máximo uma baixa graças aos índices únicos de cobrança externa, vínculo, origem e evento. Um estorno registra evento e data no mesmo lançamento, sem apagar histórico.
- `AsaasBaixaFinanceiraService` só pode ser executado com `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`, `Asaas:SandboxWebhooksEnabled=true`, `Asaas:SandboxFinancialPostingEnabled=true` e chave Sandbox configurada. A nova flag não foi habilitada no código de configuração e permanece falsa por padrão.
- Somente eventos previamente conciliados de confirmação `PAYMENT_RECEIVED` e `PAYMENT_CONFIRMED`, confirmados novamente por consulta autenticada ao Asaas como `RECEIVED` ou `CONFIRMED`, podem gerar uma baixa. Requer correspondência de valor, cobrança, titular/cliente e mensalidade ou intenção de venda. Eventos de estorno requerem situação remota compatível, baixa anterior e não podem ser reaplicados.
- Lock `sp_getapplock` transacional por cobrança externa, reconsulta do saldo da mensalidade e verificação de índices únicos no SQL Server. Nenhum usuário administrativo fictício é atribuído ao registro e os `Pagamento` manuais permanecem intactos.
- **Limite funcional intencional:** esta etapa registra no livro Asaas, mas ainda não soma as baixas ao saldo oficial do painel financeiro, não altera o status de `IntencaoVenda`, não libera carteirinhas e não executa worker ou endpoint público de escrita. A conexão ao financeiro oficial deverá ter testes de concorrência entre cobranças manuais e automáticas e política de estorno antes da ativação.
- Testes `--asaas-baixa` executaram 15 verificações com LocalDB isolado e HTTP simulado: confirmação, pendência, divergência de valor/pagador, duplicidade e estorno. Testes anteriores de conciliação e webhook, suite Asaas e compilação completa também aprovados; 0 erros e 0 avisos. Nenhum pagamento real foi feito.

## Etapa 01.08 — Saldos, historico e inadimplencia integrados (05/12/2026)

- A regra central `RegraFinanceira` soma `Pagamento` manual nao estornado e `AsaasBaixaFinanceira` nao estornada para calcular recebido, saldo e situacao, rejeitando historico duplicado ou total acima da mensalidade. Quando ocorre estorno Asaas, o saldo e a inadimplencia sao recalculados sem apagar o evento original.
- Consultas de mensalidades, inadimplencia, historico de contratos e indicadores financeiros passaram a considerar baixas Asaas por mensalidade. O historico detalhado mostra origem `Asaas`, identificador da cobranca externa e operador nulo, preservando os lançamentos manuais. O numero de estornos inclui os dois meios.
- Registro e cancelamento manual de pagamentos tambem consultam o livro Asaas para impedir superpagamento e cancelamento enquanto houver baixa ativa. `AsaasCobrancaReservaStore` consulta ambos os meios ao validar saldo restante antes de gerar nova cobranca.
- A baixa Asaas adquiriu o mesmo lock SQL `Financeiro:Contrato:{id}` utilizado pelo modulo manual **antes** do lock por cobranca externa, impedindo atualizacoes simultaneas sobre o saldo do contrato.
- Cobertura de `--asaas-baixa`: pagamento externo quita mensalidade, lancamento manual excedente rejeitado, estorno reabre saldo e situacao vencida. Regressao: `--financeiro` (110 verificacoes), `--financeiro-administrativo` (16), `--asaas-sql`, build completo aprovado com 0 erros e 0 avisos.
- A fonte financeira externa so sera preenchida quando forem habilitadas as flags Sandbox em ambiente devidamente configurado; nao existe worker automatico de baixa ativo e o banco de producao permanece sem migrations aplicadas por esta etapa.
- **Pendente:** testes de ponta a ponta com credenciais reais do Sandbox e eventual conciliacao com IntencaoVenda/ativacao da carteirinha. Nao ativar modo de producao sem homologacao, autorizacao e backup verificado.

## Etapa 01.09 — Status de solicitacao vinculado ao pagamento Asaas (05/12/2026)

- A baixa Asaas conciliada de uma `IntencaoVenda` agora atualiza `Status` de `AguardandoPagamento` para `PagamentoEfetuado` **na mesma transacao SQL** que registra o lancamento auditavel de `AsaasBaixaFinanceira`.
- Confirmacoes repetidas nao geram novas baixas nem alteram novamente o status. Eventos pendentes, valores/pagadores divergentes e configuracao Sandbox desativada nao modificam a solicitacao.
- Um estorno autenticado e conciliado da mesma cobranca Asaas reverte o status para `AguardandoPagamento` na mesma transacao do registro de estorno. A reversao so ocorre quando existe baixa ativa da cobranca e status atual compativel.
- Novos metodos de dominio `IntencaoVenda.ConfirmarPagamentoAsaas` e `ReverterPagamentoAsaas` encapsulam transicoes idempotentes, separadas da alteracao administrativa de status existente.
- **O pagamento nao cria beneficiario/dependentes, nao emite e nao ativa carteirinha automaticamente.** A validacao cadastral e a emissao continuam processos administrativos independentes. Nenhum endpoint ou worker executa a baixa automaticamente neste momento.
- Testes `--asaas-adesao` passaram 14 verificacoes em SQL Server LocalDB temporario e respostas HTTP simuladas, incluindo atomicidade do status e baixa, pagamentos pendentes, divergencias, repeticoes, estornos e ausencia de emissao automatica. Suite `--asaas-baixa`, `--asaas-conciliacao` e `--asaas-webhook` e compilacao completa tambem passaram (0 erros e avisos).
- Nao houve uso de credenciais reais, cobrancas reais ou migrations no banco principal. Escrita permanece desativada por padrao e restrita ao Sandbox.

## Etapa 01.10 — Interface de seleção de pagamentos na página pública (05/12/2026)

- A etapa Pagamento da página **Peça sua carteirinha** agora oferece seleção de Pix, boleto bancário e cartão de crédito, com revisão dinâmica do meio escolhido e layout responsivo existente. Os dados de cartão serão informados apenas em futuro checkout seguro Asaas, nunca coletados diretamente neste formulário.
- A antiga chave Pix estática (CNPJ) e o botão de copiar foram retirados desta tela, eliminando o fluxo legado que registrava uma intenção de venda apenas ao copiar a chave. Isso evita misturar transferência manual sem rastreamento com o futuro fluxo Asaas.
- Exibe aviso claro de que **pagamentos online estão em homologação**. Nenhum botão emite cobrança nem promete QR Code, boleto ou checkout enquanto os serviços de cliente, cobrança e consulta pública não estiverem ligados e homologados no Sandbox.
- O passo de revisão continua sem envio público de dados; preserva dados digitados somente no navegador e mostra a forma de pagamento selecionada. O endpoint administrativo pré-existente de intenção de venda permanece inalterado.
- Testes `--asaas-checkout` (8 verificações), `--asaas-adesao` (14 verificações), validação `node --check` e compilação da solução aprovados, com 0 erros e 0 avisos.
- **Pendente antes de habilitar checkout:** criar fluxo transacional para vincular cliente e reserva no backend, autorização e proteção antiabuso, envio seguro do usuário ao checkout, geração de Pix/boleto pelo Asaas, acompanhamento e confirmação, homologação com credenciais Sandbox; nenhuma cobrança real efetuada nesta etapa.

## Etapa 01.11 — Orquestração interna de checkout para adesão (05/12/2026)

- Implementado `AsaasAdesaoCheckoutService` como serviço interno de homologação, sem controlador, endpoint público, job ou agendamento. O serviço associa uma `IntencaoVenda` existente ao `AsaasClienteVinculo` e à reserva única `AsaasCobrancaVinculo`, com valores calculados exclusivamente no servidor.
- Proteção adicional: `AsaasClienteVinculo.TentativaCriacaoEmUtc` é persistido **antes** de qualquer requisição externa. A reserva do cliente utiliza `sp_getapplock` do SQL Server por intenção. Antes de tentar criar cliente, consulta-se o Asaas por referência determinística; se a primeira tentativa tiver resultado incerto, chamadas posteriores **só consultam** e não repetem o POST. A migration `20261205181516_AsaasClienteTentativaCriacao` adiciona esta coluna. **Não aplicada ao banco principal.**
- Após obter cliente vinculado, `PrepararCobrancaAsync` aceita somente `PIX`, `BOLETO` ou `CREDIT_CARD`, vencimento entre hoje (UTC) e 30 dias, confirma solicitação aguardando pagamento, reserva cobrança por intenção com o valor do banco e utiliza o orquestrador transacional previamente implementado. Erros ou resultados inconclusivos não geram novas tentativas automáticas.
- A ativação exige simultaneamente `Asaas:Enabled=true`, `Environment=Sandbox`, `SandboxWritesEnabled=true`, `SandboxCheckoutEnabled=true` e chave de API Sandbox em fonte de segredos. A nova opção `SandboxCheckoutEnabled` não foi habilitada em `appsettings`; portanto, permanece **desativada por padrão**.
- Teste `--asaas-checkout-sql` em LocalDB temporário (apagado depois do teste) cobriu bloqueio de configuração, meios/vencimentos, criação e persistência de cliente e cobrança com HTTP simulado, reentrada sem novo POST, falha após envio e proteção contra repetição em timeout. Também passaram `--asaas` e `--asaas-sql` e o build Release da solução com 0 avisos/erros.
- **Ainda pendente para checkout público:** fluxo público autorizado com proteção contra abuso/solicitações repetidas, identificador estável do pedido e recuperação, validação e apresentação segura de URLs de pagamento do Asaas, testes reais de Sandbox e implantação de migrations em banco de homologação, além de worker de conciliação e confirmação webhook. Nenhum usuário pode pagar pelo checkout nesta etapa e nenhum pagamento real foi realizado.

## Etapa 01.12 — Checkout público protegido, somente em homologação (05/12/2026)

- Criada API pública `api/integracoes/asaas/checkout-publico` para registrar pedido, consultar situação e solicitar cobrança. Todas as operações exigem token de recuperação de 256 bits enviado no cabeçalho `X-Checkout-Token` e são limitadas por taxa de requisições. O token não é incluído na URL nem no banco: persiste-se somente seu hash SHA-256, com validade de 24 horas.
- O `AsaasCheckoutPublicoService` usa lock SQL por token para tornar reenvios idempotentes: um reenvio com os mesmos dados reaproveita o pedido; a tentativa de mudar os dados de um token vinculado é rejeitada. Esta garantia vale **por token**, não deduplica automaticamente solicitações com tokens diferentes.
- O formulário público comunica com a API através de `CarteirinhaController` e `IntencaoVendaApiClient`, com antiforgery e um limite próprio de 5 requisições/minuto por IP; os pedidos são validados e o valor é calculado pelo backend com base no plano e quantidade de dependentes, nunca pelo navegador.
- Incluídos data de nascimento do titular em `IntencaoVenda` (coluna opcional para preservar registros legados), validação da maioridade para novos checkouts, CPFs de titular e dependentes, quantidade de dependentes e dados de nascimento e parentesco. A interface utiliza `crypto.getRandomValues` e conserva o token apenas na sessão do navegador.
- Um botão de **checkout de teste** só é renderizado quando `Asaas:SandboxPublicCheckoutEnabled=true` e `Asaas:Environment=Sandbox` também estão configurados no portal Web. A API exige adicionalmente `Asaas:Enabled=true`, `Asaas:SandboxWritesEnabled=true`, `Asaas:SandboxCheckoutEnabled=true` e chave do Sandbox em configuração protegida. Todas as flags são falsas por padrão, sem adicionar chaves ao código ou ao Git.
- Somente URL HTTPS com host exatamente `sandbox.asaas.com` e pagador/valor/identificador de cobrança conferidos é apresentada ao solicitante; dados de cartão nunca passam pelo formulário PVHSAUDE. O pedido pode ser recuperado com o token válido até sua expiração. Não há ativação automática de carteirinha após abrir a fatura.
- Migration `20261205182638_AsaasCheckoutPublicoToken`: adiciona tabela `AcessoPublicoIntencao` com índices únicos por pedido e hash do token, além de `DataNascimento` opcional em `IntencaoVenda`. Migration testada em LocalDB isolado; **não aplicada manualmente ao banco principal**.
- A API existente chama `Database.MigrateAsync` quando inicia: portanto, **não iniciar a API com o banco principal sem revisar previamente as migrations pendentes e realizar backup validado**. Nenhuma chave do Asaas, cobrança real ou confirmação de pagamento foi utilizada nesta etapa.
- Ainda pendente de liberação: testes reais de ponta a ponta no Sandbox com credenciais próprias, validação de links de pagamento do ambiente, implantação controlada das migrations, política de antifraude/validação de contato, worker de conciliação e confirmação com webhooks antes de habilitar qualquer cobrança em produção.

## Etapa 01.13 — Processador de conciliação e baixa Sandbox (05/12/2026)

- Adicionado `AsaasSandboxConciliacaoWorker`, hospedado na API, que processa em lotes de até 50 eventos da inbox financeira a cada 30 segundos **somente mediante opt-in explícito**. Para ativar, são necessárias simultaneamente `Asaas:Enabled`, `Asaas:Environment=Sandbox`, `Asaas:SandboxWebhooksEnabled`, `Asaas:SandboxFinancialPostingEnabled`, `Asaas:SandboxWorkerEnabled` e a chave `Asaas:ApiKey`. A flag adicional `SandboxWorkerEnabled` não está configurada e é falsa por padrão.
- O worker reutiliza os serviços auditados de conciliação e baixa. O conciliador compara cada evento armazenado com a cobrança e o pagador recuperados da API do Asaas, e a baixa só ocorre com status remoto de pagamento confirmado; após estorno, a solicitação retorna a aguardando pagamento, preservando o lançamento para auditoria.
- O webhook agora permite somente os quatro eventos financeiros suportados pelo financeiro: `PAYMENT_RECEIVED`, `PAYMENT_CONFIRMED`, `PAYMENT_REFUNDED` e `PAYMENT_REFUND_IN_PROGRESS`. Eventos alheios são rejeitados. Logs do worker exibem apenas a categoria técnica de erro, nunca tokens, payloads ou dados cadastrais.
- Testes `--asaas-worker` verificam banco SQL LocalDB temporário, opt-in desativado, cobrança ainda pendente, confirmação, baixa única, evento duplicado, estorno e reprocessamento sem duplicar. Regressões do checkout, da adesão, do webhook, da conciliação e do financeiro também foram executadas com respostas HTTP simuladas.
- **Homologação real ainda pendente:** não foi encontrada chave `Asaas:ApiKey` no User Secrets local da API. Nenhuma chamada autenticada à API real do Asaas Sandbox foi realizada e nenhuma cobrança real foi emitida.
- **Cautela de implantação:** a API aplica migrations automaticamente na inicialização. Não apontar a API de homologação para o banco principal sem backup validado e revisão das migrations pendentes. Testes desta etapa utilizam banco temporário e não alteram o banco principal.

## Etapa 01.14 — Preflight da homologação real do Asaas (05/12/2026)

- Conferida a documentação oficial do Asaas: uma conta Sandbox separada e sua chave própria são necessárias; a API de testes usa https://api-sandbox.asaas.com/v3. Nenhuma credencial do ambiente de produção deve ser usada.
- Incluído `scripts/Testar-Homologacao-Asaas.ps1` para verificar a presença das credenciais no User Secrets (ou variáveis de ambiente) **sem imprimir seus valores**, o estado das flags e a existência do risco de aplicação automática de migrations ao iniciar a API. O script não inicia a API e não se conecta ao Asaas por padrão.
- O parâmetro `-ValidarMigrations` gera SQL idempotente do EF Core **offline**, substituindo temporariamente a connection string do processo por um nome descartável, sem aplicar as migrations e descartando o arquivo SQL após a inspeção automatizada.
- O parâmetro `-ExecutarTestes` executa os testes isolados `--asaas-worker`, `--asaas-checkout-publico` e `--asaas-checkout-sql` em LocalDB temporário, sem utilizar o banco principal.
- Corrigido o filtro do `AsaasSandboxConciliacaoWorker` para ignorar confirmações e estornos já efetivados. Antes, os primeiros 50 registros antigos podiam monopolizar o lote e impedir a leitura de eventos mais novos. A regressão cria 65 eventos antigos para verificar que um novo estorno segue sendo atendido.
- Verificação local: chave `Asaas:ApiKey` não encontrada no User Secrets da API; configurações Asaas ausentes dos arquivos JSON inspecionados; nenhum teste autenticado com Asaas Sandbox foi efetuado. A produção permanece desligada e sem migração do banco principal.
- **Procedimento posterior, quando houver credencial Sandbox:** criar/confirmar conta separada em https://sandbox.asaas.com/, gravar a chave apenas no User Secrets local/gerenciador de segredos (jamais no Git, em print ou no chat), configurar as flags do Sandbox separadamente na API e no Web, apontar para banco exclusivo de homologação com backup/isolamento verificado e configurar webhook de teste com token exclusivo. Somente então realizar uma cobrança de teste e validar confirmação, duplicidade e estorno.
- **Alerta geral de segurança:** foram identificadas outras credenciais em arquivo de desenvolvimento no repositório. É recomendável removê-las do controle de versão e rotacioná-las por canal seguro em uma etapa de manutenção de segredos, sem reproduzir valores nas mensagens ou documentação.

## Etapa 01.15 — Diagnóstico autenticado e somente leitura do Asaas Sandbox (05/12/2026)

- Adicionado `VerificarConexaoSomenteLeituraAsync` em `AsaasSandboxOperacoesClient`: utiliza exclusivamente `GET https://api-sandbox.asaas.com/v3/customers?limit=1&offset=0`, valida o formato de lista, envia os headers `access_token` e `User-Agent`, não devolve dados dos clientes e não realiza nenhum POST.
- Exige opt-in `Asaas:SandboxReadProbeEnabled=true`, além de `Asaas:Enabled=true`, `Asaas:Environment=Sandbox` e chave presente; erros de autorização, resposta inválida ou configuração de produção não são interpretados como conexão bem-sucedida.
- Criada suíte `--asaas-probe` com respostas HTTP simuladas e sem acesso externo. A opção `--asaas-probe-live` usa exclusivamente chave do armazenamento de segredos, é invocada somente por comando explícito e desabilita escritas no contexto do diagnóstico. Não precisa iniciar API ou conectar a banco.
- O script `scripts/Testar-Homologacao-Asaas.ps1` recebeu o parâmetro `-TestarConexaoLeitura`, que só executa GET autenticado quando detectar a credencial; `-ExecutarTestes` inclui a suíte simulada. Nenhuma flag de operação real foi habilitada e não foram aplicadas migrations ao banco principal.
- Estado verificado nesta etapa: **chave Asaas Sandbox ausente**; portanto, consulta real e primeira cobrança Sandbox **não realizadas**. O diagnóstico simulou respostas 200, 401 e JSON inválido. Compilação da solução aprovada com zero erros e avisos.
- Quando a chave própria da conta Sandbox estiver configurada, executar `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Testar-Homologacao-Asaas.ps1 -TestarConexaoLeitura` no repositório. Não transmitir, colar ou registrar a chave em Git, chat ou logs. O teste apenas de leitura deve preceder qualquer homologação de escrita.

## Etapa 01.16 — Concorrência na criação de clientes e pré-requisito da homologação (05/12/2026)

- Revalidado o pré-flight: nenhuma credencial `Asaas:ApiKey` foi encontrada e as flags Sandbox continuam desativadas. Por isso, não houve consulta autenticada externa nem emissão real de cobrança de teste.
- Revisada a reserva durável do cliente em `AsaasAdesaoCheckoutService.GarantirClienteAsync`: `TentativaCriacaoEmUtc` é gravado sob lock SQL por intenção antes do `POST`. Outra execução para a mesma intenção consulta o Asaas, mas não repete o `POST` enquanto a primeira tentativa está pendente ou após resultado incerto.
- Adicionado teste real de concorrência no SQL Server LocalDB (`--asaas-checkout-sql`): a primeira chamada HTTP simulada fica pausada durante o `POST` e a segunda execução, usando outro `DbContext`, deve retornar sem criar outro cliente; o primeiro envio, ao concluir, vincula o cliente único. Também preservados testes de timeout, reconciliação e idempotência de cobrança.
- Regressão aprovada: `--asaas-checkout-sql`, `--asaas-probe`, `--asaas-checkout-publico`, `--asaas-adesao` e `--asaas-baixa`; compilação Release da solução com zero avisos e erros. Nenhuma migration foi adicionada ou aplicada ao banco principal.
- Para realizar a primeira homologação autenticada, é necessário criar/configurar uma chave da conta independente `https://sandbox.asaas.com/` no armazenamento seguro local e validar primeiro a conexão somente leitura. A chave nunca deve ser enviada por chat, registrada em logs ou incluída no Git.

## Etapa 01.18 - Primeira autenticacao real aprovada no Asaas Sandbox (05/12/2026)

- A chave de homologacao foi instalada localmente pelo usuario no User Secrets, sem envio da nova credencial ao chat nem adicao ao codigo ou Git.
- O preflight remoto confirmou Asaas:Enabled habilitado e Environment=Sandbox; flags de escrita, checkout, baixas financeiras e worker permaneceram desabilitadas.
- Executado scripts/Testar-Homologacao-Asaas.ps1 -TestarConexaoLeitura no DESKTOP-MI73RHO. Resultado: PASS: autenticacao Sandbox validada por consulta GET somente leitura, exit code 0.
- Nenhuma cobranca, cliente ou alteracao no banco principal foi criada nesta validacao. As proximas fases sao homologacao controlada de escrita, webhook, baixa financeira e estorno em banco isolado.

## Etapa 01.19 — Primeira tentativa real de Pix no Asaas Sandbox (05/12/2026)

- Criado o executor explícito `--asaas-pix-live` no projeto de testes. Utiliza exclusivamente a conta Asaas Sandbox, credencial existente nos User Secrets e o banco independente `(localdb)\\MSSQLLocalDB / PVHSAUDE_AsaasSandbox_PixHomologacao`. O banco de homologação é persistente para preservar referências e evitar reenvios; **não usa a conexão nem o banco principal**.
- Teste com cliente inteiramente fictício, sem contato real informado, e cobrança PIX de **R$ 5,00**. Um pedido de teste e a referência externa da cobrança são gravados no LocalDB antes das requisições. O executor só permite as escritas enquanto seu próprio processo está rodando; as flags de escrita da API/Web, o worker e a baixa financeira permanecem desativados.
- Resultado real: autenticação por GET aprovada; cadastro externo do cliente de teste concluído; `POST /v3/payments` retornou **HTTP 400 (Bad Request)**. O motivo detalhado do erro não foi extraído da resposta, e não se deve assumir uma causa única.
- Uma nova execução fez somente a reconciliação por `GET`, **não encontrou cobrança** para a referência reservada e não repetiu o POST. A solicitação local continua marcada para conciliação, impedindo duplicidades.
- Diagnóstico adicional somente de leitura via `scripts/Diagnosticar-Asaas-Sandbox.ps1`: `GET /v3/myAccount/status/` retornou `general=PENDING`, `commercialInfo=PENDING`, `bankAccountInfo=PENDING`, `documentation=PENDING`; `GET /v3/pix/addressKeys` retornou **zero chaves Pix**. São pendências possivelmente relacionadas à rejeição da cobrança.
- **Ação pendente no painel Sandbox:** concluir os dados comerciais, bancários e documentais conforme requisitos do Asaas e verificar ativação de recebimentos Pix. Após regularização, conferir novamente o status por GET. Não reenviar a mesma cobrança automaticamente, nem aplicar a migration em produção. A primeira cobrança não foi criada com sucesso; não houve pagamento, webhook confirmado, baixa financeira ou emissão de carteirinha.
- Referências oficiais: https://docs.asaas.com/reference/consultar-situacao-cadastral-da-conta e https://docs.asaas.com/docs/faq-sandbox.

## Etapa 01.20 — Nova conta Sandbox, cobranca Pix validada (05/12/2026)

- O usuario confirmou criacao de nova conta Asaas Sandbox e instalou sua nova chave localmente. A conta antiga e seus registros de homologacao nao foram reutilizados.
- O diagnostico autenticado retornou HTTP 200 com general, commercialInfo, bankAccountInfo e documentation = APPROVED; ainda havia zero chaves Pix em /v3/pix/addressKeys.
- O executor --asaas-pix-live foi direcionado exclusivamente ao banco de homologacao independente (localdb)\\MSSQLLocalDB, base PVHSAUDE_AsaasSandbox_PixHomologacao_Conta02, com referencia externa nova e reserva persistida antes do envio.
- Resultado real: cobranca PIX Sandbox de R$ 5,00 criada, vinculada ao pedido e confirmada por consulta GET; ID pay_0_6i83fq14h3fg6i, status PENDING, fatura https://sandbox.asaas.com/i/0_6i83fq14h3fg6i.
- Nao houve pagamento efetivo, baixa financeira, ativacao de carteirinha, webhook ou operacao no banco principal. Flags de escrita, baixa e worker da API/Web continuam desabilitadas. Proximo passo: homologar confirmacao simulada e processamento seguro do webhook somente em ambiente isolado.

## Etapa 01.21 — Confirmacao de pagamento Sandbox e baixa isolada (05/12/2026)

- Introduzido teste explicito --asaas-confirmacao-live, com banco persistente LocalDB exclusivo da segunda conta Sandbox. Antes do POST, valida identificador, valor de R$ 5,00, referencia externa, cliente e status remoto.
- Executado o endpoint exclusivo de homologacao POST /v3/sandbox/payment/pay_0_6i83fq14h3fg6i/confirm. Resultado 200: simulacao confirmada; GET autenticado retornou RECEIVED.
- Sem expor a API principal, foi inserido um EVENTO SINTETICO local de confirmacao na inbox para exercitar AsaasWebhookConciliador e AsaasBaixaFinanceiraService contra o status real RECEIVED. Resultado: uma baixa unica de R$ 5,00 no LocalDB, adesao ficticia com status de pagamento efetuado apenas no banco de teste e reprocessamento idempotente.
- Webhook REAL entregue pelo Asaas NAO foi testado; seu token e sua URL publica nao estao configurados. O worker da API, a baixa financeira da API principal e a emissao de carteirinha permanecem desativados. Nao houve movimentacao de recursos reais.
- Regressao: testes --asaas-webhook, --asaas-baixa e --asaas-worker aprovados; build Release sem erros nem avisos.
- Referencia oficial: https://docs.asaas.com/reference/confirmar-pagamento

## Etapa 01.22 — Reforco dos testes de autenticacao do webhook Sandbox (05/12/2026)

- Cobertura adicional em --asaas-webhook: token adulterado deve falhar, ambiente Production deve rejeitar webhook Sandbox e token igual a chave de API deve ser rejeitado.
- Todos os 20 cenarios do teste SQL isolado aprovados, incluindo autenticacao, limite de payload, deduplicacao, concorrencia e rejeicao de eventos invalidos; compilacao Release do projeto de testes com zero erros e avisos.
- Nenhuma URL publica, token operacional de webhook, worker ou baixa no banco principal foi ativado. A entrega REAL do webhook Asaas permanece pendente de endpoint HTTPS de homologacao isolado e configuracao segura de segredo separado.
- O comando graphify update . nao foi concluido por erro do wrapper de Python envolvendo caminho com espacos; esta falha de ferramenta nao afeta os testes C#.
