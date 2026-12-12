# PVH Saúde — Parcelamento Asaas: fase 4, emissão supervisionada e segurança financeira

Data: 12/12/2026. Escopo: **somente código e testes locais em Sandbox**. Esta entrega não coloca o parcelamento no site público, não modifica a VPS e não libera recebimentos reais.

## Componentes implementados

- `AsaasCobrancaReservaStore.PrepararParcelamentoAsync`: utiliza `sp_getapplock` em SQL Server por solicitação, marca `ReconciliacaoPendente` antes de qualquer POST e autoriza somente a primeira tentativa. Reentradas posteriores consultam a API por GET, sem repetir a emissão.
- `AsaasParcelamentoOrquestrador`: serviço interno supervisionado, **sem rota pública, worker ou registro automático de execução**. Exige todas as flags Sandbox, contrato `CREDIT_CARD`, referência persistida, preço do banco, quantidade e política de preço imutáveis. Compara o total recalculado à reserva para bloquear mudanças de tarifa depois da gravação.
- `AsaasSandboxOperacoesClient`: métodos para localizar o agrupamento por `externalReference`, criar o primeiro pagamento parcelado com `installmentCount` + `totalValue` e conferir todos os pagamentos via `GET /v3/installments/{id}/payments`.
- Conferência exige mesmo ID de agrupamento, meio `CREDIT_CARD`, cliente Asaas, referência externa, identificadores únicos, numeração 1..N, quantidade N e soma dos valores exatamente igual ao total reservado. Não confundir o valor da primeira parcela com o total da adesão.
- `AsaasCobrancaReservaStore.VincularParcelamentoAsync`: vincula o ID do primeiro pagamento e o ID do agrupamento na mesma transação SQL, depois da conferência. Um timeout ou divergência conserva o estado incerto para revisão humana.
- O fluxo de emissão avulsa rejeita reservas com `QuantidadeParcelas > 1`, impedindo POST indevido no formato com `value`.
- `AsaasWebhookConciliador` e `AsaasBaixaFinanceiraService`: bloqueiam explicitamente o processamento financeiro avulso de grupos parcelados **antes da consulta externa** e também após o bloqueio transacional. Uma parcela recebida isoladamente não dá baixa na adesão nem libera carteirinha.

## Cobertura de testes

- `--asaas-parcelamento-emissao-sql`: testes mock + SQL Server LocalDB com registros separados e API falsa. Verifica criação (GET, POST único, GET do grupo), reentradas, consulta dos IDs, payload sem dados de cartão, timeout, conciliação sem duplicidade, soma divergente, desligamento de flags, bloqueio dos métodos avulsos e ausência de baixa ou ativação após pagamento de uma parcela.
- `scripts/Testar-Regressao-Asaas-Offline.ps1` agora inclui a nova suíte e preserva todas as suítes existentes.
- Os bancos usados pelos testes são criados com nome isolado e apagados ao final; não há chamadas de pagamento reais nem credenciais do Asaas nesses testes.

## Pendências antes de homologar de ponta a ponta

1. Criar tabela de parcelas do agrupamento com IDs individuais de cobrança Asaas e estados próprios, recebimentos, estornos e chargebacks, com migração e preservação do histórico.
2. Adaptar recepção e reconciliação de webhook para cada parcela com valor/cliente/status, mantendo idempotência e impedindo dupla baixa.
3. Definir e implementar política comercial de liberação da carteirinha (quitação integral ou outra condição formal de elegibilidade), com aprovação e testes; **nenhuma parcela isolada pode ser tratada como quitação integral**.
4. Integrar o serviço supervisionado ao checkout público **somente após** ledger, testes de autorização, consentimento do valor total e configuração administrativa persistida, com bloqueio por padrão.
5. Validar payload, cartão de teste aprovado/recusado, agrupamento e webhooks pela API oficial Sandbox e fazer auditoria da homologação na VPS.
6. Preparar cliente Production separado, revisar migrations pendentes, segredos versionados, backups, rollback e aceite financeiro antes de habilitar produção.

## Segurança operacional

- Nenhuma rota pública, automação de cobrança ou worker chama o novo orquestrador nesta fase.
- `Asaas:Parcelamento:EmissaoSandboxEnabled` não foi habilitado na VPS.
- O banco SQL da VPS, containers e serviços permanecem intocados por este desenvolvimento; o banco Production continua com o Asaas financeiro desabilitado.
- Documentação oficial do Asaas: https://docs.asaas.com/docs/criar-uma-cobranca-parcelada e https://docs.asaas.com/reference/list-payments-of-a-installment.
