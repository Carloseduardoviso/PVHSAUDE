# PVH Saúde — Fase 17: estornos, chargebacks e reversões no ledger Asaas Sandbox

Data: 12/12/2026. Implementação em **C# e SQL LocalDB**, sem deploy nem alterações de bancos remotos.

## Fundamentação no Asaas

A documentação oficial descreve dois fluxos relevantes:

- **Chargeback perdido ou não contestado:** `PAYMENT_CHARGEBACK_REQUESTED` pode ser seguido de `PAYMENT_REFUNDED`, cujo status remoto autenticado é `REFUNDED`.
- **Chargeback vencido pelo estabelecimento:** pode surgir `PAYMENT_AWAITING_CHARGEBACK_REVERSAL`, seguido, após reversão concluída, de `PAYMENT_CONFIRMED` ou `PAYMENT_RECEIVED`. Não equiparar o mero aviso de reversão à restituição efetiva do crédito.
- **Estorno antes da confirmação:** o webhook `PAYMENT_REFUNDED` pode chegar antes da conciliação local do evento anterior; o status remoto autenticado continua sendo requisito.
- Estorno parcial (`PAYMENT_PARTIALLY_REFUNDED`) e estorno em processamento (`PAYMENT_REFUND_IN_PROGRESS`) não equivalem a estorno integral concluído.

Referências oficiais:
- https://docs.asaas.com/docs/webhook-para-cobrancas
- https://docs.asaas.com/docs/contestando-um-chargeback
- https://docs.asaas.com/docs/testando-em-sandbox

## Implementações

1. Em `AsaasParcelaControle.Estornar`, permitir `Pendente` ou `Chargeback` para `Estornada` **somente sob o reconciliador existente, que autentica o pagamento por GET e valida o estado `REFUNDED`**, além da transição original `Recebida` para `Estornada`. Evento e data de confirmação/disputa, quando existentes, permanecem gravados; não apagar provas históricas.
2. A política de elegibilidade considera válido o estorno terminal com `EventoEstornoId` mesmo quando não havia chegado confirmação anterior. A existência de estornos ou chargebacks sempre impede quitação e liberação automática.
3. A prévia de risco mantém a classificação de risco **pelo histórico de chargeback**, mesmo se o estado final da parcela passou a `Estornada`. A API também inclui contagem `ParcelasComHistoricoChargeback`, distinta de `ParcelasEmChargeback` (estado atual).
4. `PAYMENT_AWAITING_CHARGEBACK_REVERSAL` **não** reativa parcelas automaticamente. Um `PAYMENT_RECEIVED` posterior sobre uma parcela em `Chargeback` fica pendente de validação transacional adicional de reversão; o erro não confirma nem consome o webhook. Essa reativação é uma lacuna conhecida e exige nova política e auditoria robusta.
5. `PAYMENT_PARTIALLY_REFUNDED` e `PAYMENT_REFUND_IN_PROGRESS` não são aplicados como `PAYMENT_REFUNDED`, evitando baixar integralmente crédito com estorno parcial/pendente.
6. Não foi criada nova rota pública, worker, POST Asaas, migration, baixa de adesão ou ação que modifique o status da carteirinha.

## Validação

- Nova suíte C# `--asaas-parcelas-reversoes-sql`: 22 verificações em SQL LocalDB e HTTP mock, transações de webhook e ledger, idempotência, eventos recebidos fora de ordem, prova remota de estorno, histórico conservado, chargeback não revertido sem evidência, estorno parcial/em andamento, bloqueio Production e nenhuma alteração financeira de adesão.
- Runner principal C# `--asaas-regressao-offline` ampliado para **31 suítes**.
- Cálculos e dados simulados, nenhuma credencial verdadeira ou chamada externa Asaas.
- Não inclui os dois preflights antigos escritos em PowerShell. O projeto continua a usar apenas testes C# como critério automatizado desta fase.

## Próximas pendências

- Definir política comercial/jurídica de reversão e reativação da carteirinha.
- Implementar rastreamento autenticado da **resolução do chargeback** (inclusive `chargeback.status=REVERSED`) com eventos ou snapshots remotos verificáveis, trilha auditável e transições sob lock SQL.
- Persistir vencimentos individuais comprovados para regras de inadimplência.
- Homologar os status e webhooks oficiais no Asaas Sandbox com identificação por parcela antes de qualquer habilitação financeira real.
- Revisar migrations pendentes, segredos, backup e rollback da Hostinger.

## Controle de implantação

Na inspeção somente leitura: produção API/Web/Caddy/SQL e homologação API/Web healthy. `Asaas__Enabled=false` em produção, e `Asaas__SandboxWritesEnabled=false`, `Asaas__SandboxCheckoutEnabled=false`, `Asaas__SandboxFinancialPostingEnabled=false` em homologação. Nenhum deploy, alteração de container ou migration executada. Arquivos `graphify-out` preexistentes não devem ser incluídos no commit.
