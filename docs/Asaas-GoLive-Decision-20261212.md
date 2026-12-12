# PVHSAUDE - Avaliacao de Go/No-Go Asaas em producao (12/12/2026)

## Decisao
**NO-GO para habilitacao financeira Asaas Production hoje no estado atual do codigo.** O site PVHSAUDE permanece publicado e saudavel, com a integracao Asaas real desabilitada. Nenhum deploy ou alteracao na producao deve ocorrer sem atender aos criterios abaixo.

## Evidencias positivas (consultas executadas)
- VPS Hostinger `srv1986196`, `/opt/pvhsaude`, acesso SSH autenticado. Docker API, Web, Caddy e SQL Server em producao saudaveis; API e Web de homologacao saudaveis.
- HTTPS publico da VPS `pvhsaude.com.br`: HTTP 200, certificado TLS validado (`ssl_verify_result=0`).
- Git da VPS HEAD `1a0ebec` e desenvolvimento `f016f4d` no inicio desta avaliacao. Entre esses commits nao ha mudancas em `src`, `scripts`, `compose.yaml` nem `Caddyfile`: apenas documentacao. Nao ha necessidade de deploy para sincronizar o codigo funcional.
- Configuracoes locais da VPS em `Caddyfile` e `compose.yaml` ainda nao versionadas; nao sobrescrever. Homologacao opera com Compose separado em `/root/pvhsaude-homologacao`.
- SQL Production `PVHSAUDE` e SQL Sandbox `PVHSAUDE_HOMOLOGACAO` separados por banco na mesma instancia; ambos ONLINE.
- Backup `PVHSAUDE_PreDeploy_20261211_152756.bak` existe e `RESTORE VERIFYONLY` retornou 'The backup set on file 1 is valid'. Isso verifica legibilidade, nao substitui teste de restauracao nem backup atual da janela de mudanca.
- Compilacao Release da solucao em 12/12/2026: 0 erros, 0 avisos. Regressao Asaas offline em 12/12/2026: 16 suites, 318 verificacoes, 2 suites mock, retorno 0.
- Asaas Sandbox: webhook ativo apontando para `hmlg.pvhsaude.com.br`, `interrupted=false`; cobranca PIX da base de homologacao consultada por GET com status `RECEIVED` e `deleted=false`.

## Bloqueios concretos para ativacao financeira em Production
1. `src/Api/Services/AsaasEnvironmentPolicy.cs` rejeita explicitamente `Asaas:Environment=Production` com `Asaas:Enabled=true`. Remover esse bloqueio sem clientes Production, testes e segregacao completa seria inseguro.
2. Os fluxos operacionais existentes ainda usam `AsaasSandboxConsultaClient`/`AsaasSandboxOperacoesClient` e exigem gates Sandbox; cliente Production operacional segregado nao foi homologado.
3. Produção configurada `Asaas__Environment=Production` e `Asaas__Enabled=false`, com todas as flags Sandbox inspecionadas falsas. Nao alterar flags sem o novo modelo, testes e aceite.
4. Banco Production possui 54 migrations e parou em `20261211132215_AsaasWebhookFilaSegura`; homologacao possui tambem `20261211140831_AsaasWebhookFilaRecuperacao` e `20261211142019_AsaasWebhookAuditoriaDecisao`. Revisar migrations, integridade e backup atual antes de aplicar qualquer delta.
5. Homologacao tem 2 registros no legado `AsaasEventoWebhook` (1 identificador sintetico, 1 formato oficial `evt_` / `pay_`), mas zero entradas em `AsaasEventoRecepcao` e `AsaasEventoFila`; confirmar reentrega idempotente e fluxo novo completo.
6. Testes Sandbox ponta a ponta PIX, boleto, cartao hospedado, webhook, conciliacao e baixa/ativacao ainda nao possuem aceite fechado. Status `RECEIVED` consultado no Asaas nao autoriza baixar financeiramente ou liberar carteirinha sem conciliacao.
7. Credenciais sensiveis nao vazias estao em `src/Api/appsettings.Development.json` versionado, incluindo `Jwt:SecretKey`, `Prometheus:Password` e `ActiveDirectory:Password`; verificar exposicao, remover de Git e rotacionar conforme necessidade, sem imprimir valores.

## Sequencia de Go-Live segura
- Revisar/rotacionar segredos versionados e validar backup novo com teste de restauracao isolada e rollback de release.
- Implementar e testar cliente Production separado, credencial Production protegida fora do Git, identidade SQL/conta imutavel e gates de operacao por etapa; nao usar credenciais Sandbox.
- Concluir homologacao externa e idempotencia, incluindo consulta ao Asaas e processamento sob supervisao, sem duplicar cobrancas.
- Executar suites, validacao SQL, testes de carga minima e seguranca; obter aceite de ativacao financeira com escopo exato de flags, limites e criterios de rollback.
- Fazer deploy controlado, preservar `Caddyfile`/Compose na VPS, inspecionar health, logs, webhooks e confirmar rollback disponivel.

## Acoes realizadas nesta avaliacao
Somente consultas, compilacao e testes locais; nenhum reinicio, deploy, migracao, criacao de cobranca, baixa financeira ou troca de flags na VPS. A presente documentacao nao e autorizacao para ativar producao.
