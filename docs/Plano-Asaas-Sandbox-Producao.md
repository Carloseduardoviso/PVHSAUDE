# Plano de finalizacao Asaas — Sandbox e Production

## 01.73 — Auditoria de arquitetura (10/12/2026)
- Clientes AsaasSandboxConsultaClient e AsaasSandboxOperacoesClient usam host Sandbox fixo.
- Gates Sandbox espalhados por checkout publico, adesao, mensalidade, segunda via, orquestrador, inbox, conciliador, baixa, worker e Web.
- As quatro entidades Asaas possuem indices sem discriminador de ambiente. Nao reutilizar registros Sandbox em Production.
- Decisao proposta: deployments e bancos fisicamente separados, com identidade persistente de ambiente/conta validada antes de qualquer operacao Asaas. Nao permitir troca de ambiente em banco existente nem presumir origem de registros legados; inventariar e bloquear ambiguidades. Manter isolamento tambem nas consultas e no financeiro.
- Credenciais externas ao Git, hosts fixos por ambiente, flags independentes e fail-closed. Nenhuma ativacao nesta etapa.

## Cronograma
- [x] 01.73 Auditoria de arquitetura e plano
- [x] 01.74 Configuracao independente e testes negativos
- [ ] 01.75 Isolamento persistente de ambiente/conta e migracoes revisadas
- [ ] 01.76 Clientes HTTP por ambiente e validacao de links
- [ ] 01.77 Vinculacao de clientes e idempotencia
- [ ] 01.78 PIX
- [ ] 01.79 Boleto
- [ ] 01.80 Cartao via checkout hospedado
- [ ] 01.81 Webhooks autenticados e segregados
- [ ] 01.82 Conciliacao e baixa automatica
- [ ] 01.83 Cancelamentos e estornos autorizados
- [ ] 01.84 Monitoramento e auditoria
- [ ] 01.85 Homologacao externa Sandbox ponta a ponta
- [ ] 01.86 Regressao e seguranca
- [ ] 01.87 Configuracao Production e gate de infraestrutura
- [ ] 01.88 Homologacao controlada Production com autorizacao especifica
- [ ] 01.89 Aceite final

Proxima etapa: 01.74. Nao habilitar operacoes Production antes do isolamento persistente, aceite Sandbox, backup restaurado e autorizacao de implantacao. WhatsApp permanece pausado. Nenhuma chamada externa, migration ou alteracao financeira realizada na auditoria.

## Etapa 01.74 — Configuracao separada e validacao fail-closed (10/12/2026)
- Adicionada `src/Api/Services/AsaasEnvironmentPolicy.cs`: URLs oficiais fixas por ambiente, slots `Asaas:Sandbox:ApiKey` e `Asaas:Production:ApiKey`, verificacao de prefixos (`$aact_hmlg_` e `$aact_prod_`) e recusa de combinacoes inseguras. Slots novos sao de preparacao, sem mudar clientes HTTP Sandbox legados.
- `src/Api/Program.cs` valida a secao Asaas na inicializacao, quando presente; falha antes de iniciar a API em configuracao inconsistente. O endpoint Production ainda nao e utilizado por nenhum cliente e nao executa HTTP.
- Production com `Asaas:Enabled=true` permanece **explicitamente bloqueada** ate segregacao persistente, migracoes, testes e autorizacao. Flags de Sandbox e `Asaas:ApiKey` legado nao podem ser usados na instancia Production. Nenhuma configuracao e habilitada por padrao.
- Testes isolados `--asaas-ambientes`: 15 PASS cobrindo endpoints fixos, ausencia de confianca cruzada, flags, divergencia de credenciais, valores de ambiente e bloqueio da Production ativa. Build da solucao e projeto de testes Release: 0 erros e 0 avisos.
- Configurar segredos exclusivamente em armazenamento protegido separado por implantacao. O slot legado `Asaas:ApiKey` segue usado por clientes Sandbox e precisa ser migrado na 01.76 sem regressao. As chaves dos novos slots **nao** sao carregadas automaticamente pelos clientes atuais.
- OBSERVACAO DE SEGURANCA: existe senha SMTP preenchida no arquivo de desenvolvimento versionado. Valor nao incluido neste relatorio; antes de producao, retirar do versionamento/rotacionar credencial e avaliar historico Git. Nao comitar novas credenciais.
- Nao houve alteracao de banco, migracao, webhook, worker ativo, requisicao financeira ou ativacao de Production. Proxima etapa: 01.75 isolamento por ambiente e conta, incluindo plano de dados legados e verificacao transacional.
- Fontes Asaas: https://docs.asaas.com/reference/comece-por-aqui e https://docs.asaas.com/docs/autentica%C3%A7%C3%A3o-1 .

## Etapa 01.75 — Isolamento persistente, implementacao parcial (10/12/2026)

- Entidades locais `AsaasClienteVinculo`, `AsaasCobrancaVinculo`, `AsaasEventoWebhook` e `AsaasBaixaFinanceira` recebem `AmbienteAsaas`. A migration `20261210201456_AsaasAmbienteSegregacao` acrescenta as quatro colunas e restricoes de dominio, com valor inicial Sandbox para o legado (historicamente exclusivo de homologacao). **Antes de aplicar em qualquer banco existente, revisar os registros legados; o valor padrao nao e comprovante de origem.**
- A migration contem `AsaasAmbienteBanco`, tabela de identidade persistente singleton (Id=1), com AmbienteAsaas, DatabaseIdentity e ContaAsaasIdentidade. **Nao insere marcador automatico**. A identidade da conta neste momento e um identificador INTERNO vinculado a implantacao, nao prova de titularidade remota Asaas; a identidade remota precisa ser conferida na homologacao da API.
- `AsaasDatabaseGuard.VerificarAsync` usa consulta SQL somente leitura e compara os tres valores. `src/Api/Program.cs` executa esse gate ANTES do `Database.MigrateAsync`, quando `Asaas:Enabled=true`. Banco sem marcador, divergente, inacessivel ou com ambiente errado impede iniciar a integracao. Produção continua bloqueada pelo gate 01.74.
- Configuracoes esperadas para instancia Sandbox habilitada: `Asaas:DatabaseIdentity` e `Asaas:Sandbox:AccountIdentity` (GUIDs nao vazios), alem de todas as demais restricoes preexistentes. O marcador deve ser provisionado somente pelo operador autorizado DEPOIS de revisar backup, banco alvo, credenciais, conta Sandbox e schema.
- Na revisao de migracoes ocorreu desenvolvimento PARALELO do modulo MenuCredenciamento, no mesmo repositório. Foram separadas as operacoes SQL das migrations `AsaasAmbienteSegregacao` e `MenusCredenciamento`. O SQL gerado offline mostrou duas migrations distintas. A migration `CredenciadoMenuDinamico` tambem pertence ao trabalho paralelo; nao a editar para concluir Asaas.
- Validacoes: projeto de testes compilou com 0 erros (2 avisos no `CredenciadoService`, trabalho paralelo); `--asaas-ambientes` **23 PASS**, inclusive comparacao incorreta de banco/conta/ambiente; regressao 01.74 anterior: **16 suites/262 PASS** mais mocks offline. Nova suite `--asaas-sql` NAO concluiu: EF Core `PendingModelChangesWarning`, causado por modificacoes de modelo simultaneas ainda sem migration final. Nao suprimir o aviso.
- Pendencias de aceite da 01.75: estabilizar as migrations do outro modulo, executar novamente migrations em banco LocalDB DESCARTAVEL e testes Asaas SQL/webhook; revisar backfill do legado e testar gate com marcador real em banco isolado, sem ativar operacoes externas.
- Nao houve `database update` ou alteracao no banco principal, cobranca, webhook externo, worker, habilitacao Production, commit ou push nesta etapa. Nao executar API com `Asaas:Enabled=true` antes de provisionar a identidade no SQL sob aprovacao.
- Proxima etapa de codigo apos validar isolamento: 01.76, clientes HTTP por ambiente e validacao de links. Producao permanece desabilitada.

## Etapa 01.76 — Endpoints oficiais, clientes HTTP e transicao de credenciais (10/12/2026)

- Confirmadas URLs oficiais em https://docs.asaas.com/reference/comece-por-aqui: Sandbox `https://api-sandbox.asaas.com/v3`; Production `https://api.asaas.com/v3`. Chaves e contas independentes.
- `AsaasApiRequestPolicy.CriarUri` centraliza geracao das URIs de cada ambiente a partir de caminho relativo, exige HTTPS/host oficial e caminho sob `/v3/`; bloqueia caminhos absolutos, caminhos de fuga, fragmentos e enderecos maliciosos. A selecao do endpoint Production **nao** ativa seu uso HTTP.
- `ExigirChaveSandbox`, `TemChaveSandbox` e `TemChaveHomologacaoSandbox` suportam a migracao controlada de `Asaas:ApiKey` para `Asaas:Sandbox:ApiKey`, sem compartilhar chaves com Production. Se ambos existirem e forem diferentes, interrompe operacao em vez de escolher arbitrariamente. Nova chave exclusiva Sandbox pode ser usada quando a instancia estiver homologada e a identidade SQL estiver verificada.
- Clientes `AsaasSandboxConsultaClient` e `AsaasSandboxOperacoesClient` utilizam politica central de URI/credencial. Rotas existentes e `access_token` mantidos, sem alterar fluxo transacional ou executar chamadas externas.
- Gates dos servicos de adesao, orquestracao, mensalidades, checkout publico, conciliacao, baixa e worker reconhecem o slot Sandbox separado sem abrir Production. Webhook rejeita token que seja igual a chave antiga **ou nova**.
- A configuracao `Asaas:Environment=Production` com `Asaas:Enabled=true` continua intencionalmente BLOQUEADA. **Ainda nao foi criado cliente HTTP operacional Production**, cuja liberacao depende de fechar segregacao dos dados, homologacao Sandbox e trilha de autorizacao. Nao adicionar chave real em `appsettings`/Git.
- Testes unitarios `--asaas-ambientes`: 39 PASS (inclui 7 rotas inseguras, dois hosts oficiais, chaves legadas e novas e rejeicoes cruzadas). `--asaas`: PASS da infraestrutura de cliente e controles transacionais. Testes separados em `--asaas-sql` e `--asaas-webhook` verificam isolamento e deduplicacao em LocalDB descartavel.
- Validacao do marcador SQL em `AsaasReservaSqlTests`: banco sem identidade rejeitado; identidade correta aceita; banco ou conta divergentes rejeitados. Nenhum banco operacional modificado.
- Trabalho paralelo de menus no mesmo repositório permanece intacto; nao executar commit abrangente que inclua arquivos de outro modulo.
- Proximo bloqueio de entrega Production: inventario de registros legados, assinatura do SQL aplicado, confirmacao de conta Asaas por API autorizada, webhook HTTPS externo e teste ponta a ponta PIX/boleto/cartao. Liberacao financeira real somente apos aceite especifico.

## Verificacao consolidada — 10/12/2026

- Regressoes anteriores repetidas com sucesso: `Testar-Regressao-Asaas-Offline.ps1 -PularCompilacao` => **16 suites, 266 verificacoes, 2 preflights mock, exit 0**. Essa execucao antecedeu os ultimos testes novos de slot e token.
- Build Release da solucao e do projeto de testes: **0 erros, 0 avisos**; depois do build do projeto de testes, suites `--asaas-ambientes`, `--asaas` e `--asaas-webhook` aprovadas com `LATEST_TEST_ASSEMBLY_OK`. Incluem verificacao HTTP por `Asaas:Sandbox:ApiKey` e rejeicao do mesmo valor como token de webhook.
- Novo teste em `AsaasReservaSqlTests` validou a tabela persistente `AsaasAmbienteBanco` em banco descartavel, rejeitando falta de marcador, banco divergente e conta divergente. Teste `--asaas-sql` passou com retorno 0.
- Gerado o script idempotente APENAS da migration Asaas em `docs/sql/AsaasAmbienteSegregacao-REVISAR-NAO-EXECUTAR.sql`. **Nao executar** sem backup, inventario de legado e revisao de DBA. Nenhum migration update ou requisicao Asaas externo ocorreu.
- A 01.75 tem implementacao/testes locais aprovados, mas permanece com aceite de implantacao pendente (legado, identidades reais e ambiente-alvo). A 01.76 tem clientes Sandbox e selecao de URI por ambiente implementados/testados, mas CLIENTE Production continua nao operacional ate as etapas de homologacao e liberacao.
- Asaas Production e operacoes financeiras reais continuam desligadas. Nao realizar commit de mudancas do modulo paralelo de credenciamento inadvertidamente.

## Etapa 01.77 — Reforco de vinculacao, idempotencia e ambiente (10/12/2026)

- Reutilizada a infraestrutura ja existente de reservas transacionais `sp_getapplock`, referencias externas estaveis, consulta por `externalReference` antes de POST e estado `ReconciliacaoPendente` depois de tentativa incerta. Nao repetir POST apos timeout nem trocar cliente/cobranca remota vinculada.
- Nas quatro entidades `AsaasClienteVinculo`, `AsaasCobrancaVinculo`, `AsaasEventoWebhook` e `AsaasBaixaFinanceira`, introduzido `ExigirAmbiente`. Servicos de adesao, reserva, conciliacao, baixas, consulta de segunda via e pagamentos de mensalidade rejeitam vinculos divergentes; consultas por pagador em conciliacao/baixa passam a exigir `AmbienteAsaas = Sandbox`.
- Testes unitarios `--asaas` incluem rejeicao explicita de ambiente divergente em cliente, cobranca, evento e baixa, compilados com **0 erros e 0 avisos**. Passaram testes de ambiente, persistencia e mock HTTP sem requisicoes externas.
- Regressao alvo: **7 suites PASS**: `--asaas-sql`, `--asaas-conciliacao`, `--asaas-baixa`, `--asaas-adesao`, `--asaas-webhook`, `--asaas-mensalidade-checkout` e `--asaas-segunda-via`. LocalDB descartavel e HTTP simulado, sem chamadas reais ou mudancas no banco de producao.
- Status: **codigo da 01.77 implementado e testes locais aprovados**, ainda sem aceite de ambiente externo. Etapas de SQL/identidade e HTTPS de homologacao/Production pendentes. Nao habilitar operacoes reais e nao criar conta ou chave de producao automaticamente.
- Proximo foco de desenvolvimento: 01.78 — finalizacao PIX no Sandbox, com homologacao ponta a ponta antes de habilitar Produção. Nenhuma migracao operacional, commit ou push executado nesta etapa por coexistirem alteracoes do modulo de credenciamento no mesmo working tree.

## Etapa 01.78 — Reforco da exibicao e recuperacao de PIX Sandbox (10/12/2026)

- O checkout de adesao e a segunda via ja recuperavam as instrucoes PIX da cobranca vinculada por `GET /v3/payments/{id}/pixQrCode`; esta etapa adiciona `AsaasPixPayloadValidator` ao cliente `AsaasSandboxOperacoesClient`, antes de retornar o texto ou a imagem para a interface. Apenas valida, nao cria PIX nem altera valores.
- Valida a estrutura TLV EMV/BR Code, a indicacao `br.gov.bcb.pix` e o CRC-16/CCITT-FALSE completo. Recusa texto truncado, caracteres de controle, CRC divergente e instrucao malformada. Exemplo BR Code do contrato OpenAPI do Asaas testado. A imagem continua com validacao de assinatura PNG; payload valido pode ser apresentado sem imagem valida.
- Verifica `expirationDate` quando retornado. Suporta data com fuso explicito, data simples e o formato documentado pelo Asaas `yyyy-MM-dd HH:mm:ss` sem fuso, interpretado como horario civil `America/Sao_Paulo` e nunca como fuso local do servidor. Datas nao reconhecidas ou ja expiradas ocultam texto e imagem. **Revalidar no Sandbox externo a timezone e a disponibilidade desse campo**.
- O codigo da fatura e exibido apenas se vinculo, pagador, valor, status, modalidade e URL HTTPS oficial permanecerem consistentes. Consulta nao cria cobranca; evento/webhook sozinho nao confirma pagamento, e nenhuma carteira e liberada ao abrir uma fatura.
- Atualizados os fixtures offline do checkout e da segunda via para BR Code valido com CRC. Testes negativos para payload malformado, CRC adulterado, data expirada em ISO e no formato sem fuso, data futura e imagem invalida.
- Testes executados em LocalDB descartavel com HTTP simulado: build Release `Usuario.FormTests` com **0 erros e 0 avisos**; suites `--asaas-checkout-publico`, `--asaas-segunda-via` e `--asaas-meios` aprovadas, retorno 0. Nao foi realizada chamada externa nem movimentacao financeira. Outros testes completos do modulo permanecem disponiveis para a regressao final.
- **Etapa 01.78 concluida somente no codigo local**, sem homologacao externa de PIX (criacao e pagamento Sandbox, webhook HTTPS, confirmacao e conciliacao). A ativacao financeira Production continua bloqueada; nenhum banco operacional recebeu migrations nesta etapa.
- Proximo desenvolvimento: 01.79 — revisar codigo de boleto; 01.78 permanece com aceite de homologacao externo pendente. Referencia: https://docs.asaas.com/reference/obter-qr-code-para-pagamentos-via-pix

## Etapa 01.79 — Validacao da linha digitavel do boleto (10/12/2026)

- O checkout e a segunda via ja recuperavam `identificationField` exclusivamente por GET `/v3/payments/{id}/identificationField`, apos conferencia de ID, modalidade, titular, valor, status e host de fatura. Esta etapa reforca a aceitacao do resultado, sem gerar novo boleto.
- Introduzido `AsaasBoletoLinhaValidator`, que exige exatamente 47 digitos de boleto bancario de cobranca (permite apenas espacos, pontos e hifens como formatacao), valida DVs dos tres campos em modulo 10 e DV geral do codigo de barras em modulo 11. Linhas truncadas, longas, com caracteres invalidos ou digitos adulterados nao sao exibidas. O fluxo nao aceita boletos de arrecadacao de 48 digitos; estes nao fazem parte da modalidade BOLETO implementada.
- `AsaasSandboxOperacoesClient.ConsultarInstrucaoPagamentoAsync` so devolve linha digitavel quando passa a validacao. A consulta nao e comprovante de liquidacao nem habilita carteirinha. Reemissao de mesma solicitacao nao repete POST e nao troca o meio de pagamento.
- Usado exemplo de linha digitavel de 47 digitos apresentado no guia oficial de cobrancas via boleto do Asaas como fixture de teste, com testes negativos para DV de campo adulterado, DV geral adulterado, truncamento, comprimento e caracteres invalidos. Em caso de divergencia, ocultar a linha e preservar o acesso seguro a fatura hospedada, quando sua identidade foi confirmada.
- `dotnet build tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release`: 0 erros, 0 avisos. Suites offline `--asaas-meios`, `--asaas-checkout-publico` e `--asaas-segunda-via`: PASS em LocalDB descartavel, retorno 0. Nao houve transacoes financeiras reais.
- Etapa **implementada no codigo local e validada offline**; homologacao em conta Asaas Sandbox real e verificacao do recebimento por webhook continuam pendentes. Nao foi aplicado `database update` no banco operacional e nao habilitar Production.
- Proxima etapa 01.80 — Cartao de credito via checkout hospedado do Asaas: conferir protecoes de redirecionamento e nao coletar dados de cartao no PVH Saude.
- Referencias: https://docs.asaas.com/docs/cobrancas-via-boleto e https://docs.asaas.com/reference/obter-linha-digitavel-do-boleto .

## Etapa 01.80 — Cartao de credito via Fatura Asaas (10/12/2026)

- Fluxo escolhido e preservado: cobranca `POST /v3/payments` com `billingType=CREDIT_CARD`, referencia externa estavel e cliente vinculado; pagador informa dados de cartao **somente na Fatura hospedada pelo Asaas**, via `invoiceUrl`. PVH Saude nao possui form para numero, CVV ou vencimento. Este fluxo **nao utiliza o produto separado Asaas Checkout /v3/checkouts**; os eventos financeiros sao de cobranca, e nao `CHECKOUT_PAID`.
- Novo `AsaasCartaoFaturaPolicy`: para cartão no Sandbox aceita apenas `https://sandbox.asaas.com/i/{identificador}`, sem usuario/senha, fragmento, query, caminho extra, escape codificado, porta nao padrao ou dominio alternativo. Em `AsaasCheckoutPublicoService` e `AsaasSegundaViaBeneficiarioService`, o link de cartao e checado antes de chegar ao navegador. O JavaScript `carteirinha-checkout.js` aplica checagem adicional.
- Testes `--asaas-meios` verificam 11 URLs inseguras bloqueadas, `invoiceUrl` valida aceita, `POST` de cartao com `billingType=CREDIT_CARD` sem `creditCard`, `creditCardHolderInfo`, `creditCardToken` ou parcelamento e sem aprovacao financeira ao abrir a fatura. Tambem mantidos testes de idempotencia e de meio remoto divergente.
- Validacao local: `node --check` sem erros; `dotnet build tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release`: **0 erros, 0 avisos**; suites `--asaas-meios`, `--asaas-checkout-publico`, `--asaas-segunda-via` e `--asaas`: **PASS**, `CARD_TESTS_OK`.
- Importante: a restricao de formato `/i/{identificador}` foi definida para o padrao conhecido do projeto e do exemplo simulado. **Confirmar a forma exata de `invoiceUrl` na conta Asaas Sandbox antes de homologar**, para nao bloquear eventual rota legitima diferente.
- Etapa 01.80 concluida no codigo e testes offline; aguardam homologacao real Sandbox, webhook, conciliacao e aceite Production. Nenhuma cobranca real, migracao de banco operacional ou liberacao de producao foi realizada. Proxima etapa: 01.81 — Webhooks autenticados e segregados.
- Referencia: https://docs.asaas.com/docs/cobrancas-via-cartao-de-credito

## Etapa 01.81 — Webhooks autenticados e ambiente segregado (10/12/2026)

- A inbox Sandbox existente usa `asaas-access-token`, comparacao em tempo constante, opt-in independente, limite de 32 KiB e deduplicacao por ID do evento. Sem baixa financeira no recebimento HTTP. Esta etapa reforca a rejeicao explicita de campos opcionais `environment` divergentes do Sandbox antes da gravacao. O campo do webhook **nao prova origem**; autorizacao continua pelo token e conciliacao via GET autenticado.
- A selecao da cobranca na conciliacao agora exige `AmbienteAsaas=Sandbox` antes de chamar a API externa. O worker filtra eventos e baixas pelo mesmo ambiente, sem processar outro ambiente por engano. O marcador persistente de banco/conta permanece validado no startup.
- Novos testes HTTP do webhook rejeitam `environment=Production` no evento e no objeto `payment`, com HTTP 400 e nenhuma gravacao. Testes existentes confirmam token invalido (401), JSON malformado (400), excesso de 32 KiB (413), deduplicacao, concorrencia, inexistencia de baixa antes de conciliacao e filtro de cliente/valor/meio.
- `dotnet build tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release`: **0 erros, 0 avisos**. Suites `--asaas-webhook`, `--asaas-conciliacao`, `--asaas-baixa` e `--asaas-worker`: **PASS** (`WEBHOOK_0181_TESTS_OK`). Banco LocalDB temporario e respostas HTTP simuladas, sem chamadas reais ao Asaas.
- Etapa 01.81 concluida em codigo/testes offline. **Nao homologada externamente**: ainda faltam webhook HTTPS real, entrega/reenvio no Sandbox autorizado, verificacao do ambiente SQL/conta e aceite de financeiro. Nenhuma mudanca no banco operacional ou habilitacao Production nesta etapa.
- **Debito:** nao implementado. O codigo permite exclusivamente `PIX`, `BOLETO` e `CREDIT_CARD`; cartao de debito nao pode ser anunciado ate confirmar suporte/fluxo real no Asaas e implementar com testes. PIX QR Code e PIX Copia e Cola sao duas instrucoes de uma mesma cobranca PIX.
- Proxima etapa 01.82: endurecimento de conciliacao e baixa, homologacao ponta a ponta (Sandbox) e comprovacao operacional sem liberar dinheiro real.

## Etapa 01.82 — Estados financeiros e estorno confirmado (10/12/2026)

- Novo `AsaasEventoFinanceiroPolicy` confronta tipo de webhook com status obtido por GET autenticado antes de conciliar ou contabilizar uma baixa. `PAYMENT_CONFIRMED` exige `CONFIRMED` ou `RECEIVED`; `PAYMENT_RECEIVED` exige `RECEIVED`; `PAYMENT_REFUNDED` exige `REFUNDED`; `PAYMENT_REFUND_IN_PROGRESS` pode ser conciliado com `REFUND_REQUESTED` ou `REFUNDED`, porem so autoriza reversao financeira apos `REFUNDED`.
- **Correcao de risco financeiro:** `REFUND_REQUESTED` nao desfaz quitacao, nao reabre inadimplencia e nao modifica o livro de baixas. Apenas quando o Asaas informa `REFUNDED` o estorno pode reverter a baixa, preservando o registro original e evitando duplicidade.
- `AsaasWebhookConciliador` mantem evento de recebimento pendente enquanto a API indicar `PENDING` ou apenas `CONFIRMED` para evento `PAYMENT_RECEIVED`; novas tentativas ocorrem pelo worker sem baixa precoce. Os demais controles de valor, pagador, ID de cobranca e meio foram preservados.
- Tests offline: `dotnet build tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release`: 0 erros, 0 avisos. Suites `--asaas-conciliacao`, `--asaas-baixa`, `--asaas-worker`, `--asaas-webhook`: **PASS** (`FINANCE_0182_TESTES_OK`), usando LocalDB descartavel e HTTP simulado.
- `scripts/Testar-Homologacao-Asaas.ps1` executado **sem flags operacionais** e sem escrita: credencial de homologacao Sandbox identificada, `Asaas:Enabled` habilitado, `Asaas:Environment=Sandbox`; escrita, webhook, checkout e worker desabilitados; token de webhook nao configurado. Preflight nao prova que conta ou banco estejam homologados e nao executa pedidos. Nao iniciar API contra banco principal sem backup e verificacao de `Asaas:DatabaseIdentity`/conta.
- Etapa 01.82 aprovada somente em codigo e testes locais. Aceite externo do Sandbox ainda **PENDENTE**, incluindo webhook HTTPS autenticado, confirmacao/estorno efetivos, conciliacao, inventario do legado e migracoes revisadas antes de habilitar operacoes. Production continua bloqueada.
- Proximo marco 01.83 — preflight de deploy e homologacao ponta a ponta sob autorizacao de ambiente; nao habilitar cobrancas reais sem aceite.
- Referencias Asaas: https://docs.asaas.com/docs/webhook-para-cobrancas e https://docs.asaas.com/changelog/endpoints-para-simula%C3%A7%C3%A3o-do-fluxo-de-estorno-em-sandbox .

## Etapa 01.83 — Preflight de implantacao Sandbox sem escrita (10/12/2026)

- Criado `scripts/Verificar-Prontidao-Asaas-Implantacao.ps1`: verifica as duas formas de segredo (`Asaas:ApiKey` legado e `Asaas:Sandbox:ApiKey`), rejeita conflitos, chave de Production, GUIDs ausentes de banco/conta, flags de escrita/baixa/worker nao explicitamente desligadas e token da API de webhook ausente, fraco ou igual a API Key. A avaliacao usa env + User Secrets, sem revelar credenciais nem CPF. O `Asaas:Sandbox:AccountIdentity` e uma identificacao interna local; nao certifica titularidade remota da conta.
- Executar `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Verificar-Prontidao-Asaas-Implantacao.ps1 -ExigirPronto` para exigir pre-requisitos locais (saida 2 se houver pendencias). `-VerificarMarcadorSql` opcional executa somente SELECT no banco Sandbox explicitamente identificado, recusando banco generico `PVHSAUDE` ou com nome Production; nunca cria marcador nem faz migration. Conferir backup, ID do banco e conta antes de autorizar a consulta. Uma aprovacao local nao substitui homologacao externa nem aceite financeiro.
- Observacao da execucao no perfil conectado: credencial Sandbox reconhecida, flags de escrita/baixa/worker desabilitadas; **3 bloqueios**: `Asaas:DatabaseIdentity`, `Asaas:Sandbox:AccountIdentity`, `Asaas:WebhookAuthToken`. Marcador SQL **nao verificado**; nenhuma conexao de banco efetuada. Em modo estrito a saida foi 2 (bloqueado).
- Criado `scripts/Testar-Prontidao-Asaas-Implantacao.ps1` com **8 cenarios offline PASS** (simulacoes sem SQL nem HTTP), incluindo rejeicao de secrets divergentes, mistura com Production, ausencia de identidades, token reutilizado e worker habilitado. `dotnet build tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release`: **0 avisos / 0 erros**; `--asaas-ambientes`: PASS. Nenhuma alteracao financeira ou migration executada.
- Requisitos operacionais pendentes: identificar e inventariar o banco de homologacao exclusivo, confirmar a conta Sandbox por diagnostico autenticado somente GET, aprovar e registrar o marcador SQL persistente, preparar token separado para a API (o token do receptor de homologacao e distinto), publicar e testar webhook HTTPS, revisar scripts de migracao e testar pagamentos/simulacao no Sandbox. Nao alterar os gates de producao antes da aprovacao.
- **Achado de seguranca independente:** `src/Api/appsettings.Development.json` e versionado e possui configuracoes sensiveis em texto claro. Precisa de revisao e rotacao de quaisquer credenciais validas que ja tenham entrado no historico Git. Nao copiar valores ao chat e nao alterar automaticamente configuracoes de outros modulos durante esta etapa.
- Proximo marco: 01.84 — homologacao externa com janela autorizada e endereco HTTPS controlado. Production permanece DESABILITADA.

## Etapa 01.84 — Preparacao de homologacao externa e gates de seguranca (10/12/2026)

- Inspecionado o ambiente remoto `DESKTOP-MI73RHO`: branch `main`, receptor HTTP isolado de homologacao presente, porta local 5089 livre, token exclusivo do receptor existente e formato validado, chave Sandbox no perfil do usuario reconhecida por prefixo. Receptor parado; nenhuma URL HTTPS publica foi ativada. Nao significa que os webhooks reais estejam recebendo entregas.
- `Verificar-Prontidao-Asaas-Implantacao.ps1 -ExigirPronto`: bloqueio esperado (exit 2) por **3 pendencias** da API principal: `Asaas:DatabaseIdentity`, `Asaas:Sandbox:AccountIdentity`, `Asaas:WebhookAuthToken`. O token privado do receptor isolado nao preenche automaticamente o token da API principal. Marcador SQL nao foi lido nem provisionado.
- `Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1`: **PASS** dos prerequisitos locais do receptor, incluindo isolamento de token, flags explicitas de escrita/baixa/worker false e porta 5089 disponivel. Nao verifica o tunel, a titularidade da conta ou a homologacao da API principal.
- `Testar-Preflight-Cadastro-Webhook-Asaas-Sandbox.ps1`: **5/5 PASS** (mocks sem GET ou POST reais). `Testar-Prontidao-Asaas-Implantacao.ps1`: **8/8 PASS** (mocks sem rede, banco ou segredos expostos).
- `Testar-Homologacao-Asaas.ps1 -ValidarMigrations`: SQL de migrations idempotente gerado **offline e descartado**, sem `database update` ou alteracoes em banco principal. Credencial Sandbox detectada; gates de escrita, checkout, webhook e worker desativados.
- **Status correto da 01.84: diagnostico e preflight local concluidos; homologacao externa PENDENTE.** Para prosseguir externamente sera necessaria janela supervisionada, identificacao de banco Sandbox exclusivo, backup, configuracao de identidades/segredo exclusivo, URL HTTPS de origem confiavel e confirmacao da conta por API de leitura. Nao cadastrar webhook nem habilitar pagamentos em Production por inferencia.
- O arquivo versionado `src/Api/appsettings.Development.json` possui configuracoes sensiveis e precisa de auditoria/rotacao de segredos; tarefa independente e obrigatoria antes de disponibilizar producao. A etapa atual nao alterou esses segredos.
- Proximo marco 01.85: homologacao real em ambiente Sandbox autorizado, seguindo preflight e verificacao dos dados remotos antes de qualquer habilitacao operacional.

## Etapa 01.85 — Diagnostico real somente leitura da conta Sandbox (10/12/2026)

- Execucao real autorizada apenas de GET com chave Sandbox existente, sem POST, nenhuma cobranca criada, nenhuma configuracao remota modificada, nenhuma migration aplicada ou baixa realizada.
- `scripts/Diagnosticar-Asaas-Sandbox.ps1`: GET `/v3/myAccount/status/` -> HTTP **200**; `general`, `commercialInfo`, `bankAccountInfo` e `documentation` -> **APPROVED**. GET `/v3/pix/addressKeys` -> HTTP **200**, uma chave PIX retornada no estado **ACTIVE**. Nao foram exibidos ID, dados cadastrais, chave ou credencial.
- `scripts/Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1`: GET paginado da conta -> **0 webhook cadastrado**, 0 ativo, 0 fila interrompida, exit 0. Portanto, nao ha atualmente entrega externa confirmada do Asaas ao PVH Saude. O receptor local isolado preparado nao substitui uma URL HTTPS publica.
- Novos `scripts/Asaas-IdentidadeRemota.ps1` (verificacao pura), `scripts/Conferir-Identidade-Conta-Asaas-Sandbox.ps1` (GET sem imprimir ID ou segredo, sem redirecionamento) e `scripts/Testar-Identidade-Conta-Asaas-Sandbox.ps1`. GET real confirmou existencia de `id` remoto, mas recusou homologacao com exit **2** porque o valor esperado `Asaas:Sandbox:RemoteAccountId` ainda nao foi conferido/configurado em segredo protegido. Nao copiar ID remoto arbitrariamente nem concluir titularidade apenas por uma chave valida.
- Adicionado `Asaas:Sandbox:RemoteAccountId` ao preflight de configuracao (valor nao exibido). Os **9 testes offline de identidade** e os **9 testes offline de prontidao** passaram. O preflight do perfil real retornou exit **2**, com **4 pendencias**: GUID do banco, GUID interno da conta, ID remoto esperado da conta e token de webhook da API principal. Marcador SQL nao foi verificado.
- Status da 01.85: **GETs reais de diagnostico aprovados, homologacao ponta a ponta pendente** (sem evento HTTPS, sem registro do webhook, sem teste de cobranca ou pagamento pelo Sandbox). A etapa 01.85 nao deve ser marcada como integralmente concluida ate verificar banco isolado e recebimento de evento real. Antes de cadastrar webhook, confirmar URL HTTPS persistente, token independente, email de alerta autorizado e ambiente seguro de testes; validar igualmente id remoto esperado de conta e marker SQL.
- Proximo trabalho seguro: preparar ambiente SQL Sandbox separado e revisar backup, segredos locais e endereco de HTTPS aprovado. Escritas, baixa, worker, cadastro de webhook, Produção e pagamentos reais continuam desabilitados.
- Referencias oficiais: https://docs.asaas.com/reference/consultar-situacao-cadastral-da-conta e https://docs.asaas.com/reference/listar-chaves .
- Nota de manutencao: `graphify update .` nao completou neste ambiente devido a falha do executavel local; arquivo de cache preexistente foi preservado e excluido do commit. Esta falha nao altera os resultados dos testes de identidade e preflight.

## Etapa 01.86 — Protecao de migrations na inicializacao (10/12/2026)

- Nova `src/Api/Services/AsaasMigrationGate.cs` impede migrations automaticas no startup quando `Asaas:Enabled=true`. Mesmo que a configuracao tente habilitar `Asaas:AllowAutomaticMigrations=true`, a API falha de modo fechado antes de migrar. Com Asaas desabilitado, foi mantida a execucao automatica historica para os demais fluxos do sistema.
- `src/Api/Program.cs` agora utiliza o gate para decidir a execucao de `Context.Database.MigrateAsync()`. O marcador SQL de ambiente/conta continua sendo validado antes da construcao da aplicacao. Com Asaas ligado, a migration exige janela aprovada, backup verificado e operador de banco, fora do startup.
- Suite `--asaas-ambientes` com tres casos adicionais: Asaas inativo preserva migrations anteriores; Asaas ativo nao realiza migration automatica; tentativa de liberar migration automatica com Asaas ativo falha. **PASS, exit 0**.
- Suite `--asaas-sql` com LocalDB descartavel: **20 checks PASS**, incluindo identidade SQL, reservas concorrentes, idempotencia, conciliacao e chamadas HTTP simuladas. **Exit 0**. Build Release do projeto de testes: **0 erros/0 avisos**. Nenhuma migracao aplicada ao banco principal nem chamada HTTP externa nesta etapa.
- Status: codigo de controle implantado e testes locais aprovados; o provisionamento SQL da conta Sandbox e sua homologacao real continuam pendentes. `Asaas:DatabaseIdentity`, `Asaas:Sandbox:AccountIdentity`, `Asaas:Sandbox:RemoteAccountId` e `Asaas:WebhookAuthToken` ainda precisam de configuracao e verificacao supervisionadas.
- Proximo marco: operacao SQL de homologacao isolada com backup, analise da origem dos registros legados e verificacao do marcador persistente, sem ativar pagamentos de Production.

## Etapa 01.87 — Auditoria preventiva do SQL exclusivo de homologacao (10/12/2026)

- `AsaasDatabaseGuard` agora exige um unico registro na tabela `AsaasAmbienteBanco`, identificando explicitamente `Id=1`, ambiente e ambos os GUIDs. Uma linha extra (mesmo quando o registro principal coincide) bloqueia a inicializacao. O preflight PowerShell de identidade persistente segue a mesma regra.
- Atualizado `AsaasReservaSqlTests`: um banco **LocalDB descartavel** com dois marcadores foi rejeitado; removido o segundo marcador e restaurada a constraint de testes, o banco correto voltou a ser aceito. A suite `--asaas-sql` concluiu **22 verificacoes PASS**, retorno 0. Build Release do projeto de testes: **0 erros/0 avisos**.
- Criado `scripts/Auditar-Banco-Asaas-Sandbox.ps1`, **somente leitura**, para prevalidar as identidades e flags desligadas, confirmar nome exclusivo de banco com indicacao Asaas+Sandbox/homologacao e recusar nomes de banco gerais ou Production. Sem `-ConsultarSql`, nao abre conexao. Com `-ConsultarSql` **explicitamente autorizado**, confere `DB_NAME()`, marcador unico, identidade e se as quatro tabelas Asaas estao presentes e vazias; se houver registros, exige inventario formal de origem antes de implantar. Nao cria banco, nao aplica migrations, nao altera registros e nao revela os GUIDs.
- Criado `scripts/Testar-Auditoria-Banco-Asaas-Sandbox.ps1`: **8 cenarios offline PASS** (incluindo bloqueios de banco geral, Production, GUID invalido e worker habilitado), sem acesso SQL ou internet. Execucao do auditor sobre a configuracao atual resultou no bloqueio esperado (codigo 2), porque ainda nao existe configuracao homologada de banco exclusivo/identidades.
- **Status:** verificadores de seguranca implementados e aprovados localmente; **banco de homologacao real ainda NAO foi provisionado nem auditado**. O teste nao autoriza criar um banco sem backup, nao prova titularidade Asaas nem valida existencia ou origem de registros legados no banco principal. A futura auditoria de banco requer nome/conexao Sandbox exclusivos previamente aprovados e `-ConsultarSql`.
- Proximo passo operacional: revisao do DBA, backup de origem, criacao/seleção do banco exclusivo autorizada, inventario de legado, aplicacao supervisionada do SQL de migrations, registro seguro do marcador e reexecucao do preflight. Escritas, baixas financeiras, worker, webhook remoto e Production continuam desligados.

## Etapa 01.88 — Pacote de pre-implantacao SQL supervisionada (10/12/2026)

- Criados `scripts/Verificar-Pacote-Implantacao-Asaas-Sandbox.ps1` e `scripts/Testar-Pacote-Implantacao-Asaas-Sandbox.ps1`. O verificador **nao conecta ao banco e nao executa SQL**: somente inspeciona o arquivo de migration idempotente, confere transacao, historico EF, quatro tabelas financeiras, constraints de isolamento e ausencia de criacao de banco ou insercao automatica do marcador.
- `-ExigirPronto` exige manifesto JSON externo de aprovacao com `ambiente=Sandbox`, `bancoAprovado`, `backupVerificado`, `inventarioLegadoAprovado`, `aprovacaoDba` e `janelaAprovada` todos verdadeiros, mais o **SHA256 exato** do SQL. Sem manifesto, bloqueia a autorizacao (saida **2**). Nem um manifesto aprovado aciona execucao; esta ferramenta so faz validacao estatica.
- O SQL `docs/sql/AsaasAmbienteSegregacao-REVISAR-NAO-EXECUTAR.sql` passou nas cinco verificacoes estaticas. Sem manifesto, modo estrito bloqueou corretamente (saida 2). **Sete testes offline passaram**, incluindo hash divergente, falta de backup/DBA/inventario, Production e tentativa de inserir marcador no pacote. Nenhum banco nem API externa foram acessados.
- `dotnet ef migrations list --no-connect` identificou a migration Asaas `20261210201456_AsaasAmbienteSegregacao` e tambem migrations posteriores do modulo de credenciamento. **Nao se deve aplicar migrations indiscriminadamente** sem revisar o conjunto e as dependencias. O status de migrations aplicadas no banco real nao foi verificado.
- **Status:** pacote pronto para revisao de DBA, mas **implantacao SQL real ainda nao autorizada nem concluida**; backups, identidades protegidas, conta remota, registros legados, SQL real de destino e janela supervisionada permanecem pendentes. Nenhum comando de escrita, `database update` ou criacao de banco executado.
- Proximo trabalho: apos aprovacoes reais, verificar banco exclusivo e backup por procedimento supervisionado, revisar o SQL com DBA, aplicar somente o lote formalmente aprovado e validar os marcadores antes de habilitar Sandbox. Production continua bloqueada.
