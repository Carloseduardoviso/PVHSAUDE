# Etapa 01.49 — Retomada exclusiva Asaas e gate de homologacao

Data: 07/12/2026. Decisao: finalizar Asaas antes de qualquer nova etapa de mensageria WhatsApp. Todas as estruturas WhatsApp existentes permanecem preservadas, mas seu desenvolvimento e envio ficam pausados.

## Estado tecnico confirmado nesta etapa

- Build `dotnet build PVHSAUDE.slnx -c Release --nologo -v quiet`: **0 erros, 0 avisos**.
- 8 suites Asaas executadas com HTTP simulado e, quando aplicavel, LocalDB isolado; **161 verificacoes PASS**:
  - `--asaas`: 44
  - `--asaas-sql`: 16
  - `--asaas-webhook`: 20
  - `--asaas-conciliacao`: 12
  - `--asaas-baixa`: 18
  - `--asaas-worker`: 9
  - `--asaas-checkout-publico`: 20
  - `--asaas-checkout-sql`: 22
- `--asaas-probe` adicional: teste de diagnostico HTTP simulado aprovado, sem autenticacao remota.
- `scripts/Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1`: receptor isolado presente, porta 5089 livre, token local protegido presente. **User Secrets Asaas ausentes no computador 080001325ADPLAN**. Nenhuma consulta real, cobranca, webhook ou postagem financeira efetuada nesta etapa.
- Historico: a segunda conta Sandbox havia permitido uma cobranca PIX ficticia de R$ 5 e simulacao de confirmacao em 05/12/2026 no DESKTOP-MI73RHO. Esta execucao nao repetiu nem consultou aquela cobranca.

## Gate de homologacao Asaas (sem risco de duplicacao)

1. Utilizar computador/perfil autorizado com chave **Sandbox** valida em armazenamento secreto local, sem transferir token para Git/chat/logs. O DESKTOP-MI73RHO permanece offline neste vinculo, e a maquina atual nao tem essa chave.
2. Validar somente leitura (`scripts/Testar-Homologacao-Asaas.ps1 -TestarConexaoLeitura`) antes de qualquer escrita; conferir estado da conta Sandbox e pagamento de teste existente. Nunca repetir POST com mesma intencao apos resultado incerto.
3. Preparar HTTPS temporario supervisionado e receptor isolado, com e-mail de alerta autorizado e token de webhook diferente da API key. A maquina atual tambem nao tem `cloudflared`. Nao abrir endpoint sem validacao de 401 sem token, limites e /health.
4. Conferir webhooks existentes via GET paginado, cadastrar apenas sob autorizacao expressa e com opt-in seguro. Receber evento realmente originado no Asaas Sandbox, testar duplicidade, ordem, conciliacao, pagamento confirmado e estorno em banco exclusivo de homologacao.
5. Auditar encerramento (`Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1 -ExigirInativo`), inativar o webhook e revisar filas interrompidas antes de derrubar o tunel.
6. Validar backup/restore, migrations pendentes e rollout da API com **banco nao produtivo** antes de qualquer implantacao. A API tem `Database.MigrateAsync` na inicializacao; nao iniciar contra o banco principal sem gate de mudanca.

## Bloqueadores externos

- Ausencia de credencial da segunda conta Sandbox no perfil atual; sem consulta autenticada externa.
- Ausencia do tunel HTTPS nesta maquina; webhook real ainda sem entrega confirmada.
- Publicacao em producao permanece proibida ate aceite da homologacao Sandbox e autorizacao separada.

Proxima fase 01.50: executar diagnostico de leitura e homologacao supervisonada quando os prerequisitos estiverem disponiveis; enquanto isso, evoluir os testes internos de resistencia de webhook/conciliacao sem ativar Escritas/Worker/Financeiro.

## Etapa 01.50 — Autenticacao real no novo computador e auditoria GET (07/12/2026)

- Maquina `080001325ADPLAN`: chave da conta **Asaas Sandbox** detectada nos User Secrets locais, com prefixo de homologacao. `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`; escritas, checkout, baixas e worker permanecem desativados (flags explicitamente false para os controles criticos). Nenhuma chave, token ou dado cadastral foi exibido ou incluido no repositorio.
- `scripts/Testar-Homologacao-Asaas.ps1 -TestarConexaoLeitura -ExigirCredenciais`: **PASS**, autenticacao real verificada via GET somente leitura, exit 0. Nenhuma criacao de cobranca, cliente ou pagamento.
- `scripts/Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1`: receptor isolado presente, porta 5089 disponivel, token local valido e flags de seguranca aprovadas. A ausencia de `Asaas:WebhookAuthToken` da API principal nao interfere no receptor isolado com token proprio.
- `scripts/Diagnosticar-Webhooks-Asaas-Sandbox.ps1`: **0 webhooks** na conta Sandbox consultada, GET paginado concluido (exit 0). Nenhum webhook foi cadastrado, ativado ou removido.
- `scripts/Verificar-Janela-Webhook-Asaas-Sandbox.ps1`: gate de janela **PENDENTE** porque `cloudflared` nao esta instalado, nao existe BaseUrl HTTPS temporaria ativa e nao foi fornecido e-mail de alerta autorizado. Nao registrar webhook sem janela supervisionada e fechamento seguro.
- Banco de producao preservado, API principal nao iniciada (ela executa `Database.MigrateAsync` ao iniciar), nenhum worker ou movimentacao financeira habilitado. Graphify local preservado fora do commit.
- Proximo passo: estabelecer acesso HTTPS supervisionado no computador autorizado, conferir e-mail de alerta e cadastrar webhook **apenas mediante autorizacao expressa**, testar entrega real ao receptor isolado e desativar/auditar a fila ao encerrar. O desenvolvimento da mensageria WhatsApp permanece pausado.

## Etapa 01.51 — Preparacao local do Cloudflare Tunnel (07/12/2026)

- Executavel oficial Windows x64 do `cloudflared` baixado diretamente da URL publica de releases mantida pela Cloudflare, para `%LOCALAPPDATA%\PVHSAUDE\tools\cloudflared.exe` (fora do repositorio e sem alterar PATH global). Arquivo de 55.584.112 bytes, Authenticode `Valid`, emissor `Cloudflare, Inc.`, versao `2026.12.0` (compilada em 03/12/2026).
- O gate `scripts/Verificar-Janela-Webhook-Asaas-Sandbox.ps1` passou a aceitar o binario nessa pasta local **somente se a assinatura digital da Cloudflare for valida**, preservando a busca por executavel instalado no PATH. Nenhum tunel, servico persistente, porta publica ou receptor foi iniciado.
- Parser PowerShell e `git diff --check` aprovados. Preflight confirmou chave Sandbox, flags de escrita/baixa/worker explicitamente desabilitadas, receptor e token locais prontos, porta 5089 livre e cloudflared disponivel.
- Permanecem pendentes: URL HTTPS efemera efetivamente gerada e validada em janela supervisionada, email autorizado para alertas e autorizacao explicita para cadastrar/ativar webhook Sandbox. Nenhuma chamada de escrita Asaas, envio financeiro ou mudanca em banco produtivo foi executada.
- Proximo passo 01.52: obter email de alertas aprovado e janela supervisionada; iniciar apenas o receptor isolado e tunel temporario, verificar health/401 antes de solicitar autorizacao de cadastro e ativacao. Ao encerrar, parar tunel e receptor; auditar situacao da fila remota.

## Etapa 01.52 — Preflight com email Sandbox e receptor local (07/12/2026)

- Email de alerta de **Sandbox** indicado pelo responsavel: `carloseduardo384.45@gmail.com`. Email reservado para eventual **producao**: `kl.comercios.servicos@gmail.com`; NAO foi registrado nem usado em nenhum ambiente nesta etapa.
- `Verificar-Janela-Webhook-Asaas-Sandbox.ps1 -EmailAlerta ...`: chave Sandbox, flags de seguranca, token local, porta 5089 e cloudflared assinados aprovados; email aprovado **somente quanto ao formato**. O gate completo permanece PENDENTE por nao existir URL de tunel HTTPS temporario. Nao cadastrar webhook antes de validar conectividade e obter autorizacao explicita da janela.
- O banco fixo **exclusivamente de homologacao** `PVHSAUDE_AsaasWebhook_RecepcaoIsolada_Conta02` estava 1 migration atrasado (47 aplicadas, ultima `20261205182638_AsaasCheckoutPublicoToken`). Foi aplicada exclusivamente a migration `20261207133534_MensageriaWhatsAppOutbox` com `dotnet ef database update` e connection string explicitamente apontada ao LocalDB isolado. Depois: 48 migrations, tabela outbox existe. Nenhum dado/tabela do banco principal alterado. Nenhuma mensagem WhatsApp enviada.
- `dotnet build tests/AsaasWebhook.Homologacao/AsaasWebhook.Homologacao.csproj -c Release`: 0 erros, 0 avisos. Inicializacao posterior do receptor `--listen` aprovada somente em `127.0.0.1:5089` com `financeiro=disabled`; GET `/health` validou `sandbox-only` e financeiro desabilitado; POST anonimo em `/api/integracoes/asaas/webhook` devolveu HTTP 401. Nenhum POST autenticado foi enviado, nem evento financeiro processado.
- Receptor encerrado apos o teste e **porta 5089 confirmada livre**. Tunel nao iniciado; nenhum endpoint publico exposto. Nao houve cadastro/ativacao de webhook no Asaas Sandbox, nem operacoes reais, nem producao.
- Proximo gate 01.53: janela HTTPS supervisionada, URL temporaria real, teste HTTPS com 401 obrigatorio e verificacao da conta antes de qualquer cadastro. Cadastrar e ativar webhook Sandbox requerem autorizacao expressa e plano de inativacao/auditoria posterior.

## Etapa 01.53 — Tunel HTTPS temporario bloqueado pela rede (07/12/2026)

- Maquina `080001325ADPLAN`, conta Asaas Sandbox com **0 webhooks** em GET autenticado nesta etapa. Chave e flags criticas permanecem validas; email de alerta Sandbox autorizado pelo usuario `carloseduardo384.45@gmail.com`; email de producao mantido fora desta homologacao.
- Receptor isolado `tests/AsaasWebhook.Homologacao` iniciou no loopback `127.0.0.1:5089`, banco LocalDB exclusivo atualizado, `/health` local `sandbox-only`, `financeiro=disabled`. Nenhum POST autenticado/evento financeiro nesta etapa.
- Foram experimentados tunel Quick Tunnel `cloudflared` assinado 2026.12.0, em QUIC e alternativamente `--protocol http2`. As URLs temporarias geradas **nao** ficaram disponiveis: GET `/health` externo devolveu Cloudflare `1033` na primeira tentativa e erro de resolucao de nome na segunda. Diagnostico do `cloudflared` indicou falha de conectividade UDP/QUIC e TCP/HTTP2 para `region1.v2.argotunnel.com` e `region2.v2.argotunnel.com` na porta 7844; nao foi possivel estabelecer conexao com a edge. Nao alterar firewall da rede institucional sem autorizacao do administrador.
- Preflight fortalecido: `scripts/Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1 -ReceptorEmExecucao` aceita porta 5089 ocupada **somente** por um unico listener `127.0.0.1` cujo PID, caminho do executavel homologado e argumento `--listen` coincidam com o projeto isolado. O modo padrao continua exigindo porta livre. `scripts/Verificar-Janela-Webhook-Asaas-Sandbox.ps1` propagou esse switch; parser PowerShell aprovado; preflight `-ExigirPronto -ReceptorEmExecucao -BaseUrl ... -EmailAlerta ...` exit 0, mas nao substitui teste HTTP real.
- Falha externa bloqueou o teste sintetico HTTPS antes de qualquer POST. Nenhum webhook foi cadastrado ou ativado, nenhuma cobranca foi criada. **Os dois processos cloudflared e o receptor local foram encerrados e a porta 5089 confirmada livre.**
- Gate 01.53 permanece **PARCIAL/BLOQUEADO** para webhook real; requer rede com acesso de saida Cloudflare Tunnel TCP/UDP 7844 ou endpoint HTTPS alternativo sob administracao aprovada, e teste publico `/health`, 401 sem token e reentrega antes de qualquer registro Asaas. Producao e mensageria permanecem desligadas.

## Etapa 01.54 — Regressao offline consolidada e auditoria remota (07/12/2026)

- Computador `080001325ADPLAN`: `git main...origin/main` inicialmente em 0/0; somente artefatos Graphify locais alterados, preservados.
- Consulta autenticada de auditoria `Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1 -ExigirInativo`: **0 webhooks, 0 habilitados, 0 filas interrompidas**, exit 0, somente GET. Nenhuma mutacao remota.
- Build Release de `PVHSAUDE.slnx`: **0 erros, 0 avisos**.
- Testes isolados `Testar-Auditoria-Webhooks-Asaas-Sandbox.ps1` (14 cenarios PASS) e `Testar-Preflight-Cadastro-Webhook-Asaas-Sandbox.ps1` (5 cenarios PASS) aprovados, com rede simulada e sem POST.
- Criado `scripts/Testar-Regressao-Asaas-Offline.ps1`: compila Release (opcional `-PularCompilacao` se ja compilado), executa os dois scripts mock e 9 suites Asaas com `--no-build`, checando codigo de saida e resultado PASS por suite; interrompe na primeira falha. Script nao utiliza chave Asaas nem inicia API ou worker.
- Nova regressao consolidada validada no PowerShell 5.1 com `-PularCompilacao`: 9 suites, **170 verificacoes PASS** (44/16/20/12/18/9/20/22/9), exit 0, mocks 14+5 aprovados. Os testes SQL usam banco LocalDB isolado.
- Homologacao HTTPS real segue **bloqueada pela conectividade Cloudflare Tunnel TCP/UDP 7844** nesta rede; nao foram feitas alteracoes de firewall. Nenhum tunel/receptor publico ativado nem webhook criado; ambiente de producao e envios WhatsApp mantidos desabilitados.
- Proximo gate 01.55: executar teste de HTTPS e evento real em rede/endpoint autorizado; nao improvisar bypass de firewall institucional. Depois auditar e encerrar webhook temporario com fila controlada.

## Etapa 01.56 — Revisao da area financeira administrativa (07/12/2026)

- A pedido do responsavel, a etapa externa 01.55 (webhook HTTPS real) fica **adiada** para uso de computador/rede autorizados. WhatsApp mantido pausado, integracao Asaas continua em Sandbox, sem uso de producao.
- Revisados `src/Web/Areas/Administracao/Controllers/FinanceiroController.cs`, telas `Financeiro/{Index,Contratos,Mensalidades,Historico,RegistrarPagamento}.cshtml`, `src/Api/Controllers/FinanceiroController.cs`, `PagamentoFinanceiroService`, `ConsultaMensalidadeService`, `RegraFinanceira`, vinculos `AsaasCobrancaVinculo` e livro `AsaasBaixaFinanceira`. Ja existem fluxo manual de contrato, mensalidade, pagamento, cancelamento, estorno e controle de acesso. `RegraFinanceira` inclui baixas externas no saldo e impede recebimento acima do valor; servico de pagamento manual consulta baixas externas antes de registrar.
- Nas telas Mensalidades, Historico e RegistrarPagamento inseridos avisos claros: PIX/boleto informados manualmente nao confirmam transacoes no Asaas; registrar somente apos verificacao externa, evitando duplicidade; cancelamento/estorno administrativo nao executam devolucao bancaria, cancelamento ou reembolso no Asaas. Mudanca apenas de interface, sem endpoints financeiros novos, sem modificar permissoes ou regras de cobranca.
- `dotnet build PVHSAUDE.slnx -c Release --nologo -v quiet`: **0 erros e 0 avisos**. `--financeiro-administrativo`: **16 PASS**, exit 0. Nenhuma API, worker, tunel, webhook ou escrita financeira real iniciada.
- **Pendencia funcional**: a area administrativa ainda nao tem visualizacao detalhada dos vinculos de cobranca do Asaas/estado de conciliacao separada do historico manual; este aviso nao substitui implementacao futura de leitura segregada, permissao, filtro e testes SQL. Programar implementacao nas proximas etapas sem habilitar transacoes reais.
- Proxima etapa 01.57: detalhar consulta administrativa somente leitura sobre vinculos Asaas e confirmacoes/estornos do livro externo em banco isolado, com escopo de beneficiario e permissao, antes de habilitar qualquer operacao externa.

## Etapa 01.57 — Consulta administrativa somente leitura dos vinculos Asaas (07/12/2026)

- Criado `src/Api/Services/AsaasConsultaAdministrativaService.cs`: consulta EF Core `AsNoTracking()` exclusiva dos registros locais `AsaasCobrancaVinculo` ligados a mensalidades, contratos e `AsaasBaixaFinanceira`, com filtro SQL obrigatorio por titular (`BeneficiarioId`), vencimento (maximo 366 dias) e limite de 500 registros. Nao usa chave de API, nao chama Asaas e nao altera estado financeiro. Cobrancas originadas diretamente de intencoes de venda ficam fora desta consulta especifica de mensalidades.
- API `GET /api/financeiro/asaas/cobrancas?beneficiarioId=...&inicio=...&fim=...` adicionada ao `FinanceiroController`: autenticacao e menu Financeiro ja exigidos no controller; operacao exige `AcessoFinanceiro.ConsultarRelatorios` (Administrador/Gestor), valida filtros e retorna apenas o titular informado. Nenhum endpoint POST, worker ou permissao de escrita criado.
- Interface administrativa `Financeiro/CobrancasAsaas` e `FinanceiroApiClient` criados; acesso pela lista de mensalidades quando o titular esta selecionado. Exibe estado de vinculo separado da baixa confirmada/estornada e os identificadores de auditoria; texto informa que "Criada" nao prova pagamento e que esta consulta nao verifica o status remoto Asaas.
- Novo teste `--asaas-admin-consulta` executa migracao e consulta em **LocalDB exclusivamente isolado e temporario**, verifica isolamento entre 2 titulares, data, confirmacao/estorno, validacao de parametros, permissao do operador comum, acesso do Gestor e ausencia de pagamentos manuais. Testes 11/11 PASS, exit 0. Banco temporario removido ao fim.
- `dotnet build PVHSAUDE.slnx -c Release`: 0 erros e 0 avisos. `--financeiro-administrativo` e `--financeiro-seguranca` exit 0; esta ultima teve 72 PASS. `scripts/Testar-Regressao-Asaas-Offline.ps1` ampliado para 10 suites: **181 PASS**, e 14+5 cenarios mock aprovados, exit 0.
- Pendencias mantidas: 01.55 exige rede HTTPS autorizada para webhook Asaas real; consulta local nao afirma situacao remota em tempo real e deve ser diferenciada da conciliacao efetiva. Producao, mensageria WhatsApp, escrita Asaas, baixa financeira e worker nao foram habilitados.
- Proxima etapa: evoluir a verificacao de estados do Asaas com casos de divergencia e criterios de aceite administrativos, preservando o isolamento e o gate de producao.

## Etapa 01.58 — Diagnostico local de divergencias Asaas (07/12/2026)

- Implementado `AsaasDiagnosticoFinanceiro`: classificacao **somente leitura**, sem API externa ou escrita SQL, dos vinculos Asaas para revisao humana. Verifica valor e vencimento divergentes da mensalidade; criacao incerta; vinculo `Criada` sem identificador externo; inconsistencias de referencia, valor e comprovante da baixa; ausencia de data/evento de estorno; coexistencia de baixa Asaas ativa com pagamento manual; soma de recebimentos acima do valor da mensalidade.
- Integrado a `AsaasConsultaAdministrativaService`: consultas `AsNoTracking()` filtradas pelo mesmo beneficiario e lote de IDs retornados, maximo 500 cobrancas; os recebimentos manuais ativos e a baixa ligada ao vinculo alimentam o diagnostico de forma local. Sem chamada ao Asaas nem lancamento contabil automatico.
- API conserva mesmo GET/controle `ConsultarRelatorios`; o retorno agora inclui `Diagnostico` com `Estado` e `Alertas`. Interface Financeiro/CobrancasAsaas exibe coluna "Diagnostico local" (sem alerta local versus revisao necessaria, com motivos); **"Sem alerta local" nao comprova situacao remota nem autoriza baixa**.
- Novo `--asaas-diagnostico`: **14 testes PASS** para divergencias, confirmacoes, estornos e duplicidade manual. `--asaas-admin-consulta`: **11 PASS** em banco LocalDB temporario; `--financeiro-seguranca`: **72 PASS**. Build Release: 0 erros, 0 avisos. `Testar-Regressao-Asaas-Offline.ps1`: **11 suites, 195 PASS** + 14 testes mock de auditoria e 5 mock de preflight, exit 0.
- Sem producao, sem envios WhatsApp, sem webhooks ou transacoes novas. A etapa 01.55 (webhook HTTPS real) continua adiada ate usar rede/computador aprovado.
- Proxima etapa sugerida: reforcar testes de integracao do diagnostico sobre multiplos dados SQL e preparar criterio de aceite de reconciliacao humana; nao executar acao automatica sobre valores divergentes.

## Etapas 01.59–01.63 — Checkout de carteirinha e consulta financeira familiar (07/12/2026)

- A pedido do responsavel, desenvolvimento de checkout PIX/boleto/cartao e financeiro titular/dependentes priorizado. **Nenhuma chave de producao, habilitacao de escrita ou webhook remoto foi efetuada.**
- Checkout de "Peca sua carteirinha" agora possui UI Sandbox para QR PIX de cobranca oficial, copia e cola, linha digitavel do boleto, copia e link de pagamento HTTPS oficial. Cartao segue por link seguro de pagamento no dominio `sandbox.asaas.com`, sem trafegar dados de cartao pelo PVH. Formulario e resumo de total de plano/dependentes ja existiam; servidor calcula valor real em `IntencaoVenda.ValorTotal`; a reserva SQL idempotente preexistente continua bloqueando nova cobranca por intencao. A cobranca so e emitida ao confirmar.
- API `AsaasSandboxOperacoesClient.ConsultarInstrucaoPagamentoAsync` usa somente GET autenticado na cobranca `payments/{id}/pixQrCode` ou `payments/{id}/identificationField` (Asaas Sandbox), valida tamanho/formato do QR e linha digitavel. Resposta publica somente apos identificar token temporario de 256 bits, cobranca, valor, pagador, URL sandbox e status pendente. Valores e instrucoes inadequados sao ocultados; sem copia de credencial API ao navegador.
- Area beneficiario autenticada ganhou `GET /api/acesso-beneficiario/financeiro` e pagina Financeiro com contrato, parcela, vencimento, valor, recebido, saldo, situacao e indicacao de vinculo Asaas. `FinanceiroBeneficiarioConsultaService` filtra SQL por usuario ativo, role Beneficiario, vinculo do titular e CPF titular/dependente do mesmo cadastro; sem aceitar ID de titular fornecido pelo cliente. Dependente ve o mesmo plano familiar, nao cria cobrancas. O pagamento online nessa area continua **explicitamente desabilitado** ate implementar checkout seguro de mensalidades com permissao, lock e conciliacao.
- Regressao Release 0 erros/0 avisos. Checkout publico 25 PASS com cenarios PIX valido, base64 invalido, cobranca RECEIVED, pagador/host divergentes, token expirado e reentrada sem POST duplicado; teste de boleto por GET. Financeiro por titular/dependente em LocalDB temporario 9 PASS (isolamento entre contas, conta inativa, CPF alheio e nao gravacao). `Testar-Regressao-Asaas-Offline.ps1`: 12 suites, **209 PASS**, mais 14+5 mock PASS, sem HTTP Asaas real. Regressao de seguranca financeira e area beneficiario executadas com exit 0.
- **Pendencias e bloqueios:** homologar PIX/boleto/cartao com cobranca Sandbox real em ambiente autorizado; segunda via e pagamento de mensalidades dentro da area autenticada; fluxo da area familiar com expiracao, variacao de estados e permissao; conciliar e regularizar carteirinhas apos webhooks validados; etapa 01.55 de HTTPS publico continua pendente. Nenhuma liberacao automatica de carteirinha ou pagamento real ocorreu.

## Etapa 01.63 — Segunda via de mensalidades Asaas Sandbox (07/12/2026)

- Implementada segunda via de **cobrancas de mensalidade ja existentes**, no menu Financeiro do titular e do dependente autorizado, via API autenticada `GET /api/acesso-beneficiario/financeiro/mensalidades/{mensalidadeId}/segunda-via` e tela `Beneficiario/MinhaArea/SegundaVia`. Permite visualizar o link HTTPS do Asaas Sandbox e, se disponibilizados, QR Code PIX, Copia e Cola e linha digitavel do boleto; cartao usa apenas o checkout seguro hospedado no Asaas. Nao ha POST Asaas ou escrita financeira nessa etapa.
- `AsaasSegundaViaBeneficiarioService` valida escopo da conta ativa e CPF do titular/dependente por `FinanceiroBeneficiarioConsultaService`; verifica mensalidade e contrato nao cancelados, cobranca local no estado `Criada`, ID, valor e vencimento identicos, ausencia de baixa Asaas ativa e pagamento manual ativo; confirma via GET o ID/status/valor da cobranca remota, cliente Asaas correspondente ao titular e dominio exato `sandbox.asaas.com`. Dados de cobrança alheia, paga, divergente ou URL invalida nunca sao fornecidos.
- O opt-in `Asaas:SandboxSegundaViaBeneficiarioEnabled` nasce **false por ausencia de configuracao** e so permite leitura quando `Asaas:Enabled=true`, `Asaas:Environment=Sandbox` e credencial de Sandbox valida. Nenhuma configuracao foi ativada; nao existe geracao de cobranca no Financeiro autenticado nesta etapa. O link da listagem pode aparecer quando ha vinculo, mas a segunda via efetiva nao abre ate opt-in/autorizacao.
- Testes `--asaas-segunda-via`: **14 PASS** em LocalDB temporario e HTTP Asaas inteiramente fake, cobrindo isolamento familiar, bloqueio por opt-in, GET sem POST, titular/dependente, recebimento confirmado, pagador/valor/URL divergentes e baixa local ativa. Release: 0 erros e 0 avisos. Regressao consolidada `Testar-Regressao-Asaas-Offline.ps1`: **13 suites, 223 PASS** + 14+5 cenarios mock, exit 0.
- A homologacao da 01.55 (webhook externo HTTPS) continua pendente. Tambem pendentes: geracao de **novas** cobrancas de mensalidade com confirmacao e controle financeiro persistente, ativacao controlada de segunda via Sandbox, validacao real Asaas e sincronizacao automatica de carteirinhas. Producao e WhatsApp permanecem desabilitados.

## Etapa 01.64 — Preparacao segura da solicitacao de mensalidade no Asaas Sandbox (07/12/2026)

- Implementado checkout de mensalidade na area autenticada: tela `Beneficiario/MinhaArea/CheckoutMensalidade`, seletor PIX, cartao de credito e boleto, exibicao de saldo e vencimento, checkbox de confirmacao explicita e botao de emissao. A listagem Financeiro agora liga a pagina quando houver mensalidade em aberto sem cobranca vinculada. Cartao continua exclusivamente no checkout hospedado do Asaas.
- Criado `AsaasMensalidadeCheckoutService`: identifica o titular/dependente autenticado pelo escopo `FinanceiroBeneficiarioConsultaService`, valida saldo positivo, nao cancelamento e vinculo Asaas preexistente, calcula saldo exclusivamente no servidor e consulta cliente Asaas previamente vinculado ao titular. Para emissao usa a reserva SQL existente `AsaasCobrancaReservaStore` com `SolicitacaoId=MensalidadeId`, lock no SQL por mensalidade, `AsaasCobrancaOrquestrador` e verificacao de referencia externa antes do unico POST.
- API autenticada GET e POST `api/acesso-beneficiario/financeiro/mensalidades/{mensalidadeId}/checkout`. POST exige `Confirmar=true`, valida meio na whitelist e retorna conflito para reserva ja existente. Frontend POST MVC usa antiforgery token. Nenhum dado do cartao trafega ou e armazenado no PVH.
- **Gates fechados por padrao:** exige simultaneamente `Asaas:Enabled`, ambiente `Sandbox`, `Asaas:SandboxWritesEnabled`, credencial e novo `Asaas:SandboxMensalidadeCheckoutEnabled=true`; nenhum deles foi ativado nesta etapa. Checkbox e selecao podem ser vistos, mas o botao de emissao fica desabilitado ate autorizacao e homologacao. Nao foram realizadas operacoes remotas, baixa financeira ou liberacao de carteirinha.
- Suite `--asaas-mensalidade-checkout`: 12 verificacoes PASS com LocalDB isolado, incluindo titular/dependente, acesso entre familias, conta invalida, gates separados, whitelist, confirmacao bloqueada e reserva preexistente. `dotnet build` Release: 0 erros e 0 avisos. Regressao offline completa: **14 suites, 235 PASS** + 14+5 testes mock, exit 0.
- Pendencias: homologar emissao ponta a ponta em Sandbox autorizado, processar confirmacao pelo webhook HTTPS real (etapa 01.55 adiada), validar ciclo conciliacao/estorno e criterios de liberacao automatica da carteirinha. Producao e WhatsApp permanecem desabilitados.

## Etapa 01.65 — Correção visual do checkout e prevenção de instruções antigas (07/12/2026)

- Corrigida a mensagem fixa `A emissão da cobrança Asaas está em homologação` no JavaScript da página `Peça sua carteirinha`. Agora a mensagem responde à disponibilidade **efetiva da interface Sandbox**: com checkout habilitado, solicita revisão e confirmação para gerar cobrança de teste; sem checkout, informa que escolher um meio não gera cobrança ou instruções.
- Atualizadas as instruções na view `Carteirinha/Index.cshtml`: o PIX, boleto e cartão são opções de escolha, mas QR, linha digitável e checkout seguro apenas são disponibilizados após retorno de cobrança oficial do Asaas Sandbox, quando explicitamente habilitado. Nenhuma configuração de escrita, chave ou ambiente foi alterada.
- `carteirinha-checkout.js`: ao trocar a forma de pagamento, remove QR PIX, Copia e Cola, boleto e URL da cobrança anterior, evitando exibição de instruções incompatíveis com a seleção atual. O fluxo continua idempotente e requer confirmação explícita antes de emitir.
- Acrescentadas 3 verificações de interface (`--asaas-checkout`: 15 PASS) para a nova mensagem, clareza do fluxo e limpeza das instruções anteriores. `node --check` dos dois JS sem erro. Compilação Release com sucesso; regressão offline completa: 14 suítes, 235 PASS e 19 cenários mock, sem chamada real Asaas.
- **Pendente:** homologação real no Sandbox autorizado, ativação explícita das flags de checkout em ambiente de teste, webhook HTTPS aprovado e fluxo de validação final da carteirinha. Esta etapa não habilita pagamentos reais nem garante exibição de QR sem cobrança oficial.

## Etapa 01.65 — Validacao de instrucoes de pagamento e links de cobrancas liquidadas (07/12/2026)

- Reforcado `AsaasSandboxOperacoesClient.ConsultarInstrucaoPagamentoAsync`: QR PIX recebido como Base64 e apresentado como `data:image/png` precisa ter cabecalho PNG completo, bloco inicial `IHDR` e tamanho controlado (33 a 75.000 bytes). Respostas malformadas ficam ocultas; nunca se inventa QR Code.
- Reforcado `AsaasCheckoutPublicoService.ConsultarAsync`: o link oficial de cobranca e as instrucoes PIX/boleto so aparecem quando a adesao ainda esta `AguardandoPagamento` e a cobranca externa esta `PENDING` ou `OVERDUE`, apos conferir ID, valor e cliente. Cobrança `RECEIVED` nao reexibe link para novo pagamento. Idempotencia e verificacoes anteriores preservadas.
- Atualizados os testes `AsaasCheckoutPublicoTests` com um PNG minimo valido para mock e novo teste de Base64 de bytes arbitrarios; atualizado o mock da segunda via para PNG valido. Checkout publico: 26 PASS; segunda via: 14 PASS, ambos com LocalDB isolado e HTTP falso.
- Release: 0 erros e 0 avisos. Regressao completa offline: 14 suites, **236 PASS**, mais 14+5 cenarios mock. Nenhuma chamada real Asaas nem alteracao de chave, webhook, configuracoes ou pagamento de producao.
- Permanecem pendentes a homologacao externa autorizada no Asaas Sandbox (PIX, boleto e cartao), o webhook HTTPS da etapa 01.55 e a conciliacao fim-a-fim com elegibilidade da carteirinha. Nao liberar producao antes destas evidencias.

## Etapa 01.66 — Disponibilidade real do checkout e simulacoes de boleto/cartao (07/12/2026)

- A API agora oferece `GET api/integracoes/asaas/checkout-publico/disponibilidade`, sem credenciais ou detalhes financeiros, com apenas `habilitado: true/false` e rate limit, derivado dos mesmos gates efetivos usados para emitir: `Asaas:Enabled`, `Environment=Sandbox`, `SandboxWritesEnabled`, `SandboxCheckoutEnabled`, `SandboxPublicCheckoutEnabled` e presenca de `ApiKey`.
- O Web `CarteirinhaController.Index` agora **inicia com emissao desabilitada** e somente exibe as acoes de checkout se a configuracao Web permitir e o endpoint da API confirmar que esta habilitado. Falha HTTP/timeout oculta os controles em vez de mostrar um botao que falharia. Nenhuma chave Asaas e retornada a Web; nao muda as configuracoes ou habilita writes.
- Novo conjunto de testes offline `--asaas-disponibilidade`: API mock sem POST ou token e ocultacao de checkout quando backend nao esta pronto. A suite `--asaas-checkout-publico` verifica gates separados, inclusive ausencia de credencial e ambiente diferente do Sandbox.
- Nova suite `--asaas-meios` utiliza dois bancos SQL LocalDB temporarios e fake Asaas para validar emissao de **boleto** (linha digitavel, sem QR) e **cartao** (link seguro hospedado, sem dados sensiveis); em ambos os casos, repeticao nao gera nova cobranca, trocar de meio e bloqueado e abrir a fatura nao confirma pagamento.
- Mantida producao desligada. Esta etapa valida comportamento local e **nao equivale a homologacao real** com Asaas, pagamento externo, webhook HTTPS ou liberacao financeira/carteirinha. Essas validacoes continuam pendentes de autorizacao e configuracao controlada.
- Resultado final validado: compilacao Release sem erros/avisos; simulacao de meios BOLETO e CREDIT_CARD: 10 PASS; disponibilidade Web/API: 4 PASS; checkout publico e gates: 29 PASS; interface: 16 PASS. Regressao financeira offline final: **16 suites, 253 PASS**, 2 scripts com 14+5 cenarios mock, exit code 0. Nenhuma chamada externa ao Asaas foi efetuada.

## Etapa 01.67 — Conferencia da modalidade de cobranca na integracao Asaas (07/12/2026)

- Conferida a documentacao oficial Asaas sobre `billingType` (`docs.asaas.com/docs/guia-de-cobrancas`). O parser da API Sandbox agora inclui a modalidade informada pela cobranca remota quando o campo e retornado, sem alterar os dados previamente persistidos.
- O orquestrador bloqueia o vinculo de cobranca cuja modalidade remota **informada** diverge da reserva local, tanto no retorno do POST quanto na reconciliacao GET. Um resultado incerto permanece pendente de conciliacao manual; nenhuma repeticao automatica de POST e permitida.
- O checkout publico e a segunda via ocultam fatura, codigo PIX e boleto quando `billingType` remoto e explicitamente divergente do meio reservado. A conciliacao de webhook nao confirma o evento divergente; a baixa financeira tambem recusa essa divergencia antes de modificar o livro financeiro.
- Testes adicionados nos cenarios PIX, BOLETO, CREDIT_CARD, segunda via, webhook e baixa com simulacoes de resposta de modalidade incorreta. A validacao extra e aplicada quando a API Asaas fornece `billingType`; ausencia do campo nao e tratada como comprovante da modalidade.
- Todos os testes usam LocalDB temporario e HTTP fake. **Nao** foi executado POST real Asaas, simulacao de pagamento externo, ativacao de webhook, chave, producao ou liberacao de carteirinha.
- **Resultado validado da 01.67:** build Release 0 erros/0 avisos; checkout PIX 30 checks, boleto/cartao 12, segunda via 15, conciliacao webhook 13, baixa 19. Regressao offline total **16 suites, 259 PASS** e 14+5 mocks de webhook; exit 0. Nenhuma chave consultada nem POST/GET externo enviado durante estes testes.

## Etapa 01.68 — Resposta de emissao exige consulta Asaas autenticada (07/12/2026)

- O endpoint `AsaasCheckoutPublicoService.EmitirAsync` nao pode mais devolver a URL de cobranca obtida diretamente do POST nem cair em caminho alternativo que mostre link sem validar a situacao remota. Apos a reserva/emissao, o retorno passa **exclusivamente** por `ConsultarAsync`, que executa GET e valida identificador, cliente, valor, modalidade, status de cobranca e dominio HTTPS do Sandbox.
- Mesmo em reentrada idempotente, resposta do Asaas como `RECEIVED`, `CONFIRMED`, cancelada ou com meio divergente nao exibe link, Pix Copia e Cola, QR ou boleto reutilizavel.
- Dois novos testes asseguram que reemissao nao revela fatura paga ou modalidade remota divergente; a suite de checkout publico passou com 32 verificacoes. Build Release: 0 erros e 0 avisos; regressao Asaas offline completa: **16 suites, 261 PASS** e 14+5 cenarios mock de webhook. Nenhuma chamada remota ao Asaas e nenhuma credencial consultada.
- Continua pendente homologacao externa expressamente autorizada do Sandbox, webhook HTTPS real e liberacao da carteirinha apenas por conciliacao financeira e avaliacao cadastral. Producao, pagamentos reais e WhatsApp permanecem desabilitados.

## Etapa 01.69 — PIX Copia e Cola independente da imagem QR (07/12/2026)

- `AsaasSandboxOperacoesClient.ConsultarInstrucaoPagamentoAsync`: quando o Asaas retorna payload PIX oficial com tamanho permitido, a API o preserva mesmo se `encodedImage` estiver ausente, vazio, fora dos limites ou nao for PNG. Nenhum QR e inventado nem renderizado a partir de bytes invalidos; a consulta segue exigindo previamente uma cobranca em aberto validada em `AsaasCheckoutPublicoService.ConsultarAsync`.
- `carteirinha-checkout.js`: a caixa PIX e o codigo Copia e Cola aparecem sem depender da imagem. O QR e mostrado apenas quando sua Base64 tiver formato e limites esperados; o servidor ja valida assinatura PNG. Boleto, checkout hospedado de cartao e controles de seguranca permanecem inalterados.
- Testes adicionados para PIX sem imagem e PIX com Base64 sem PNG, confirmando preservacao do payload e ocultacao de QR incorreto; teste de interface verifica independencia entre codigo e imagem. Build Release: 0 erros e 0 avisos; `node --check` aprovado; regressao Asaas offline: **16 suites, 262 PASS**, mais 14+5 cenarios mock de webhook, exit 0.
- Nenhuma chave foi consultada nos testes, nenhum POST/GET real do Asaas foi enviado e nenhum gate foi ativado. A homologacao externa Asaas Sandbox, webhook HTTPS e liberacao efetiva da carteirinha continuam pendentes.

## Etapa 01.70 — Diagnostico de gates e credencial homologacao (07/12/2026)

- Executado `scripts/Testar-Homologacao-Asaas.ps1` sem switches de acesso externo: credencial presente e com prefixo `\u0024aact_hmlg_`; ambiente `Sandbox`, integracao `Enabled`. Gates `SandboxWritesEnabled`, `SandboxCheckoutEnabled` e `SandboxPublicCheckoutEnabled` permanecem desabilitados ou ausentes; tambem permanecem desligados webhooks, baixa financeira e worker. Nao foram iniciadas APIs nem migracoes do banco principal.
- Reforcado o gate da API publica: `AsaasCheckoutPublicoService.Disponivel` e `CriarAsync/EmitirAsync` agora exigem explicitamente credencial com prefixo de homologacao `\u0024aact_hmlg_`, alem dos tres opt-ins e ambiente Sandbox; credenciais sem prefixo ou de producao ficam bloqueadas.
- O preflight local agora informa separadamente se a chave foi configurada e se e de homologacao, sem imprimir seu conteudo; tambem indica quando os tres gates exigidos para emissao publica nao estao habilitados. Nao ativa nenhum deles.
- Atualizados os mocks `AsaasCheckoutPublicoTests` e `AsaasCheckoutMeiosTests` para prefixo de homologacao ficticio e teste negativo para chave de producao. Build Release: 0 erros e 0 avisos. Regressao offline completa: **16 suites, 262 PASS**, 14+5 cenarios simulados de webhook. Nenhuma chamada real Asaas, nenhum POST financeiro ou migracao principal.
- Pendente para homologacao externa: autorizar fase de uso real do Sandbox, confirmar configuracao segura e banco isolado, realizar diagnostico GET externo controlado, depois habilitar emissao de teste explicitamente; webhook HTTPS e liberacao da carteirinha dependem de validacao posterior.

## Etapa 01.71 — Validacao autenticada GET Asaas Sandbox e prontidao local de webhook (07/12/2026)

- Em `080001325ADPLAN` foi executado `scripts/Testar-Homologacao-Asaas.ps1 -TestarConexaoLeitura` com credencial guardada em User Secrets e flags de escrita, checkout publico, worker e baixa financeira ainda desabilitadas. **PASS**: consulta autenticada GET `customers?limit=1&offset=0` ao endpoint oficial `https://api-sandbox.asaas.com/v3/`, exit 0. Credencial e dados de clientes nao foram exibidos; nenhuma operacao POST foi feita.
- `scripts/Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1`: **PASS** para projeto receptor isolado presente, porta local 5089 livre, chave com prefixo homologacao, controles `SandboxWritesEnabled=false`, `SandboxFinancialPostingEnabled=false`, `SandboxWorkerEnabled=false` e token local do receptor presente (conteudo oculto). ID de webhook local nao encontrado. Ainda exigem verificacao externa autorizada de HTTPS e API; nenhum receptor/webhook foi iniciado ou cadastrado.
- Reforcados o preflight e o teste `--asaas-probe-live` para rejeitar antes do GET uma chave que nao possua prefixo `\u0024aact_hmlg_`. Chave jamais impressa. Build Release com 0 erros e avisos; `--asaas-probe` offline: 9 PASS.
- Proxima etapa autorizada a combinar: diagnostico GET da conta Sandbox, endpoint HTTPS e fluxo de webhook dentro de janela de testes controlada. A emissao de cobrancas PIX, BOLETO e CREDIT_CARD requer ainda opt-in explicito e ambiente de testes isolado. Producao permanece desabilitada.

## Etapa 01.72 — Webhook Asaas Sandbox isolado: validacao local HTTP sem tunel (07/12/2026)

- Estado inicial do git: `main` sincronizada em `ea6bf1f`, somente alteracoes preexistentes Graphify. `Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1`: PASS para receptor isolado, porta 5089 disponivel, chave com prefixo Sandbox, controles de escrita/baixa/worker em `false` e token local existente (nao exibido); ID local de webhook nao encontrado.
- O banco exclusivamente de teste `PVHSAUDE_AsaasWebhook_RecepcaoIsolada_Conta02` ja existia com 48 migrations. Nenhuma migration do banco principal foi executada. Compilacao Release de `AsaasWebhook.Homologacao.csproj`: 0 avisos e 0 erros.
- Receptor iniciado temporariamente, vinculado **somente** a `http://127.0.0.1:5089`, com banco isolado e sem worker/baixa financeira. O verificador aprovou a identidade do processo e `GET /health` retornou `sandbox-only`, `financeiro=disabled`.
- POST de webhook **sintetico** no loopback: ausencia de token -> HTTP 401; token incorreto -> HTTP 401; token local autorizado -> HTTP 200; reentrega com mesmo evento -> HTTP 200. Consulta parametrizada ao banco isolado confirmou **um unico** evento pendente (`ProcessadoEmUtc IS NULL`), sem baixa financeira. Nenhuma notificacao real recebida do Asaas.
- Receptor encerrado apos a verificacao e porta local 5089 novamente livre. Nenhum tunel HTTPS publico foi aberto, nenhum webhook foi cadastrado, nenhum POST externo ao Asaas foi enviado; ambiente de producao e pagamentos reais permanecem desligados.
- **Pendente:** durante janela autorizada, disponibilizar HTTPS via tunel confiavel, validar `Testar-Webhook-Asaas-Https.ps1` com hostname temporario e, apos verificar autorizacao, realizar auditoria de webhooks na conta Sandbox. Nao ativar webhook/baixa ou criar cobrancas antes do preflight aprovado.
