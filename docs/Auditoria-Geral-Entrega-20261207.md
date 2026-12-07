# Etapa 01.42 — Auditoria geral e plano de entrega do PVHSAUDE

Data: 07/12/2026. Escopo: inspecao de codigo e documentos, compilacao e regressao padrao no computador 080001325ADPLAN. Nao equivale a aceite do cliente nem a teste no ambiente de producao.

## Evidencias executadas nesta etapa

- Branch `main` em `4d460b6` na abertura; sincronizada a `origin/main` (0/0). Alteracoes locais somente em artefatos `graphify-out/`, preservadas.
- Solucao `PVHSAUDE.slnx` compilada em Release: **0 erros e 0 avisos** (exit 0).
- `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release --no-restore`: **exit 0**, com verificacoes de permissoes e rotas no log. Isso nao representa todas as suites especializadas nem testes de dispositivo.
- Inventario: 8 projetos em `src/`, 5 projetos em `tests/` (inclui receptor isolado do webhook); 22 controllers API, 17 controllers da area Administracao, 53 views administrativas e 15 views da area Beneficiario. Areas Web: Administracao, Beneficiario e Credenciado. Existencia nao prova conclusao funcional.
- `AGENTS.md` orienta uso de graphify; a ferramenta CLI `graphify` nao esta disponivel neste perfil. Nenhuma modificacao ou descarte dos arquivos Graphify efetuada.

## Matriz funcional (classificacao conservadora)

| Modulo | Evidencia observada | Situacao para entrega |
| --- | --- | --- |
| Portal publico e catalogo | Controllers e views; evidencias de responsividade anonima em Aceite-Funcional.md | Implementado; aceite visual em dispositivo pendente |
| Administracao (usuarios, banner, catalogo, contatos, planos, credenciados, empresas) | 17 controllers e 53 views administrativas, controles de permissao testados | Implementado; revisao visual autenticada e aceite pendentes |
| Area do beneficiario | Controllers, views, credencial temporaria e registros de homologacao integrada | Fluxos tecnicos testados; cadastro autonomo seguro e recuperacao sem email ainda pendentes |
| Area do credenciado e carteirinha | Controllers e evidencias de elegibilidade/QR em testes anteriores | Testes reais em aparelho fisico e aceite pendentes |
| Financeiro e mensalidades | Controllers e suite integrada documentada em Fechamento-Homologacao-20261205.md | Homologado tecnicamente em ambiente isolado anterior; validacao final de operacao e estornos pendente |
| Asaas Sandbox | Inbox isolada, testes sinteticos, scripts de auditoria e preflight | Integracao parcial; recebimento real originado no Asaas pendente |
| Implantacao | compose.yaml, Caddyfile e Gate-Producao.md | Nao liberada; faltam destino, credenciais, backup, migracoes, HTTPS e aceite |

## Bloqueadores priorizados

1. **P0 — Identidade e recuperacao de acesso:** cadastro publico apenas por CPF continua proibido fora de Development (HTTP 403). Definir e homologar metodo de verificacao de identidade e canal confiavel de recuperacao; preservar alternativa assistida ate la. Nao liberar cadastro publico inseguro.
2. **P0 — Segredos e configuracao:** revisar arquivos de desenvolvimento versionados, confirmar se valores sao reais, migrar para armazenamento seguro e rotacionar se aplicavel. Nao publicar segredos nem reescrever historico sem autorizacao.
3. **P0 — Gate de producao:** confirmar servidor, dominios/HTTPS, SQL e backups restauraveis, uploads, Data Protection, proxy, migrations, rollback e monitoramento. Exigir autorizacao expressa antes de migrar ou publicar.
4. **P1 — Aceite funcional e visual:** executar roteiro AC01–AC13 com responsavel, revisar telas autenticadas nas resolucoes alvo e validar camera/QR em smartphone real; registrar evidencias.
5. **P1 — SMTP/recuperacao:** homologar fluxo de confirmacao e recuperacao com canal autorizado; revisitar opcao de recuperacao sem email sem reduzir seguranca.
6. **P1 — Asaas:** homologar evento real em Sandbox somente com chave autorizada, email de alerta aprovado e HTTPS temporario supervisionado; auditar e desativar antes de encerrar tunel. Nao ativar producao financeira sem aprovacao separada.
7. **P2 — Regressao ampliada:** rodar suites especializadas com dependencias controladas; conferir os dois worktrees de funcionalidades (`header-usability` e `session-expiration`) antes de integrar qualquer mudanca.

## Decisao e proximo passo

**Nao liberar producao.** A compilacao e regressao padrao atuais passaram, mas faltam comprovacoes de seguranca, aceite e infraestrutura. Proxima etapa recomendada: **01.43 — corrigir ou fechar o fluxo de identidade e recuperacao do beneficiario, com testes de seguranca**, antes de prosseguir em pequenas mudancas no webhook. A estimativa percentual de conclusao nao e confiavel sem aprovacao dos requisitos funcionais e verificacao do ambiente de destino.

## Etapa 01.43 — Revogacao de codigos de confirmacao apos troca administrativa de credencial (07/12/2026)

- `PortalAcessoService` agora invalida verificacoes de confirmacao pendentes quando a credencial temporaria e ativada, quando a conta e bloqueada e quando a administracao emite ou reemite uma credencial individual. Isso complementa a invalidacao de codigos de recuperacao que ja existia.
- Operacao ocorre sob a mesma transacao/bloqueio ja utilizada para a operacao administrativa; registro pendente passa a `ConsumidoEmUtc` para evitar uso posterior. A repositorio de confirmacoes e opcional para os testes unitarios antigos, mas injetado via `IEntityRepository<>` na API real.
- `AreaBeneficiarioTests` inclui tres novos asserts de invalidacao nos cenarios de ativacao, bloqueio e reemissao; suite `--area-beneficiario` aprovada (exit 0). Build Release da solucao aprovado: 0 erros e 0 avisos. `git diff --check` aprovado.
- A verificacao de identidade para cadastro de autosservico continua pendente; cadastro apenas por CPF permanece HTTP 403 fora de Development. Recuperacao autonoma sem email nao foi implementada nem liberada. Nao executar producao sem aceite de identidade, canal confiavel e gate de infraestrutura.
- Alteracoes Graphify locais preservadas fora do commit. Nenhuma API remota financeira, worker ou banco de producao acionado.

## Etapa 01.44 — Revogacao completa de desafios apos alteracao de senha (07/12/2026)

- `AlteracaoSenhaBeneficiarioService` passou a consumir os desafios pendentes de `VerificacaoAcessoBeneficiario` alem dos de `RecuperacaoSenhaBeneficiario` durante alteracao autenticada de senha. Ambos sao invalidados sob o mesmo bloqueio e transacao que atualizam o hash da senha e rotacionam a versao de credencial.
- `AlteracaoSenhaBeneficiarioTests` recebeu teste de invalidacao de confirmacao antiga apos alteracao; nao altera o acesso de outras contas.
- Compilacao Release da solucao: 0 erros, 0 avisos (exit 0). Suite `Usuario.FormTests --area-beneficiario`: exit 0; novo caso passou e demais testes de area, confirmacao, recuperacao e alteracao foram aprovados.
- Cadastro automatico por CPF continua bloqueado fora de Development. Recuperacao autonoma sem email e verificacao de identidade para autocadastro continuam pendentes de definicao segura e homologacao; nao ha liberacao de producao.
- Nenhum banco de producao ou operacao Asaas acionado. Mudancas Graphify locais preservadas fora do commit.
