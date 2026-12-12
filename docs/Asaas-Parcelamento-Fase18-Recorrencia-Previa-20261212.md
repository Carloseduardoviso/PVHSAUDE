# PVH Saúde — Fase 18: preparação da recorrência de mensalidades Asaas (prévia C#)

Data: 12/12/2026. Código e testes apenas no ambiente local, sem deploy.

## Motivação e diferenciação

- **Parcelamento**: agrupa pagamentos relacionados a uma mesma compra; não é assinatura.
- **Assinatura**: a API `POST /v3/subscriptions` agenda a geração gradual de novas cobranças, cada qual com seu próprio `payment.id`, vencimento, status e confirmação. Criar assinatura **não** equivale a receber uma mensalidade.
- Os contratos PVH Saúde já geram mensalidades locais e podem possuir cobranças avulsas, baixas Asaas ou pagamentos manuais. Não é seguro criar uma assinatura sobre tais contratos automaticamente, pois seria possível gerar pagamentos duplicados.

## Implementação concluída

1. Novo serviço C# `AsaasAssinaturaRecorrenciaPreviaService`, registrado no DI, exclusivamente SQL `AsNoTracking` e sem POST/GET remoto:
   - Requer `Asaas:Enabled=true`, `Asaas:Environment=Sandbox` e `Asaas:Sandbox:RecurringReviewEnabled=true`. A última flag fica desligada por padrão.
   - Mapeia periodicidade PVH Saúde para ciclos oficiais `MONTHLY`, `QUARTERLY`, `SEMIANNUALLY` e `YEARLY`.
   - Valida contrato não cancelado, preço positivo com centavos, primeiro vencimento ainda não passado, mensalidades existentes, sequência e calendário contratual, valor de cada mensalidade e ausência de cancelamento.
   - Bloqueia contratos que já possuem cobranças individuais Asaas, baixas Asaas ou pagamentos manuais no conjunto de mensalidades conferido.
   - Exige cliente Asaas Sandbox identificado e vinculado ao titular.
   - Limita a conferência a 50 mensalidades, retornando bloqueio ao exceder.
   - Retorna estado e lista de motivos de bloqueio; nunca retorna CPF, nome do pagador, token, payload de cartão ou chave Asaas.
   - `EmissaoAutorizada=false` mesmo quando o calendário está íntegro: **não cria assinatura**.
2. Novo endpoint `GET /api/integracoes/asaas/admin/assinaturas/contratos/{contratoId}/previa`:
   - Autenticação de Administrador com permissão Financeiro e GUID válido, limitador de requisições e resposta sem cache.
   - Resultados 403/401/400/404/503 nos cenários de segurança.
   - Somente leitura, sem ampliar a superfície pública de pagamentos.
3. Nova suíte `--asaas-assinaturas-previa-sql` adicionada ao runner `--asaas-regressao-offline`, escrito integralmente em C#.
   - 16 verificações SQL LocalDB isolado, calendário, ausência de cliente, cancelamento, histórico, reserva prévia, segregação Production e autorização.

## Itens que AINDA faltam para assinatura real

1. Aprovar política comercial de mensalidades/recorrência: meio de pagamento, duração da assinatura, vencimento, cancelamento e escopo de cobranças locais.
2. Persistir uma entidade de intenção de assinatura, com identificador Asaas e referência externa únicos, idempotência e lock SQL antes de qualquer POST; avaliar migration/rollback.
3. Implementar GET autenticado da assinatura e de suas cobranças e reconciliação idempotente de eventos de assinatura e `PAYMENT_CREATED`, associando o pagamento gerado a uma única mensalidade PVH Saúde por competência.
4. Reconciliar `PAYMENT_RECEIVED`, estorno e chargeback por ID individual, mantendo a carteira protegida; nenhum webhook deve ser interpretado como pagamento antes de prova autenticada.
5. Testar em Asaas Sandbox oficial, incluindo timeout/reentrada sem criação duplicada e divergência de contrato, antes de ativar `POST /v3/subscriptions`.
6. Revisar segredos, migrations pendentes, restauração de backup e rollback da Hostinger. Não ativar Production antes de aprovação explícita.

## Referências oficiais

- https://docs.asaas.com/docs/criando-uma-assinatura
- https://docs.asaas.com/reference/criar-nova-assinatura
- https://docs.asaas.com/docs/assinaturas

**Nenhuma assinatura, cobrança, baixa ou carteirinha foi criada/alterada.**
Arquivos `graphify-out` existentes não integram esta fase.
