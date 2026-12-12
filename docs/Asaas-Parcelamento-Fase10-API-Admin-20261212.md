# PVH Saúde — Fase 10: API administrativa supervisionada para parcelas

Data: 12/12/2026. Código e testes locais, sem alterações na Hostinger.

## Implementado
- Novo `AsaasParcelasAdminController`, sob `api/integracoes/asaas/admin/parcelas`, com `[Authorize(Roles="Administrador")]`, verificação adicional de permissão de configuração do Financeiro e GUID autenticado do responsável.
- Endpoints POST `encaminhar` e `conciliar-pendencias`, ambos com rate limiter existente `login` (10 requisições por IP por minuto, fila zero).
- `encaminhar` exige a reserva/lease vigente, identidade do usuário e justificativa de 12 a 500 caracteres. Chama o serviço da fase 9, que vincula o evento da fila criptografada à inbox financeira, finaliza o lease e grava auditoria num commit SQL. Sem confirmar pagamento.
- `conciliar-pendencias` exige um segundo opt-in e chama o reprocessamento supervisionado de até 25 eventos do grupo. Este serviço somente aceita Sandbox e valida os valores/identificadores individualmente por GET ao Asaas antes de mudar o ledger. Nenhum POST Asaas é realizado.
- As rotas não devolvem payload de webhook, identificadores pessoais ou credenciais; os erros de entrada malformada são 400, conflito 409, bloqueio de recurso 503 e autorização negada 401/403 conforme o caso.
- Registro dos serviços internos necessários no DI da API: ponte, decisão, reconciliador, pendências e controle individual.

## Segurança operacional
- Os opt-ins exclusivos são `Asaas:Sandbox:AdminInstallmentReviewEnabled` e `Asaas:Sandbox:AdminInstallmentReconciliationEnabled`, ambos ausentes/desligados por padrão; permanecem exigidos todos os demais gates internos Sandbox, incluindo autorização da API, inspeção e revisão do lease.
- A implementação é API administrativa (não uma tela gráfica no frontend). Não há worker automático nem agendamento novo.
- O usuário autenticado deve ser Administrador com claim `Financeiro` e GUID válido. A identidade de auditoria vem exclusivamente do JWT.
- O encaminhamento nunca libera carteirinha e a conciliação de uma única parcela não promove quitação integral da adesão.

## Validação
- Nova suíte `--asaas-parcelas-admin-sql`: 18 verificações SQL local, autenticação e permissão, validação dos corpos, idempotência/lease inválido, separação de flags e bloqueio completo em Production.
- Regressão geral Asaas offline: 24 suítes, 481 verificações, mais dois scripts de preflight mock sem credenciais reais e sem rede externa.
- Sem migration nova, sem cobrança, sem alteração na VPS ou base SQL remota.

## Próximas ações
- Antes de habilitar esses endpoints em homologação, revisar a configuração RBAC e proteção dos tokens de lease, autenticação antifraude, telemetria e comportamento de rate limit por usuário por trás de proxy.
- Implementar interface administrativa com listagem sem dados pessoais, ações supervisionadas e confirmação explícita, sem divulgar tokens de lease indevidamente.
- Homologar ponta a ponta com eventos oficiais Asaas Sandbox, refinar tratamento de erros transitórios e política de retentativas; avaliar alertas de conflitos.
- Implementar e aprovar regras de elegibilidade/revogação da carteirinha, inclusive estorno e chargeback.
- Rever migrations, backups, rollback e segredos legados antes de qualquer deploy em VPS.

## VPS
- Production: API, Web, Caddy e SQL em estado healthy; `Asaas__Enabled=false`.
- HMLG: API e Web healthy; `Asaas__SandboxWritesEnabled=false`, `Asaas__SandboxCheckoutEnabled=false`, `Asaas__SandboxFinancialPostingEnabled=false`.
- Não reiniciamos containers nem aplicamos alterações remotas.
