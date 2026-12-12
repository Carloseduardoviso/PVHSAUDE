# PVHSAUDE — Homologação de meios de pagamento (12/12/2026)

## Escopo desta etapa
Auditoria de código, testes offline e consulta GET autenticada à conta Asaas Sandbox. Não criamos cobranças, clientes, links de checkout, nem alteramos flags, containers ou bancos.

## Implementação real encontrada
- Checkout de adesão suporta **PIX**, **BOLETO** e **CREDIT_CARD** (`AsaasAdesaoCheckoutService` e `AsaasCheckoutPublicoService`).
- `CREDIT_CARD` devolve fatura oficial hospedada pelo Asaas, sem receber número, CVV, nome do titular ou token no PVH Saúde. O código atual usa `billingType=CREDIT_CARD`, não a API de novo Checkout.
- `BOLETO` consulta linha digitável por GET, valida comprimento de 47 dígitos e dígitos verificadores; não emite outro pagamento para consultar uma cobrança existente.
- `DEBIT_CARD` **não está implementado** no checkout PVH Saúde. Não anunciar débito como disponível. A documentação oficial Asaas explica que dados do cartão de débito não são aceitos diretamente pela API; pagamento por débito depende da fatura hospedada e da disponibilidade efetiva na conta: https://docs.asaas.com/docs/cobrancas-via-cartao-de-credito.
- O checkout existente não apresenta seleção de parcelamento do crédito: verificar escopo/implementação antes de anunciá-lo.

## Evidências de testes executados
- Build Release `Usuario.FormTests` aprovado: zero erros, zero avisos.
- `--asaas-meios`: todos os 34 testes concluídos, incluindo boleto, cartão hospedado, URL confiável, prevenção de POST duplicado e bloqueio de aprovação de carteirinha por mera abertura da fatura.
- `--asaas-checkout-publico`: 40 verificações aprovadas, incluindo checkout PIX, boleto e segurança do token.
- Consulta GET à conta Asaas Sandbox `GET /v3/payments?limit=100&offset=0`: **2 cobranças PIX**, **zero de boleto** e **zero de cartão de crédito** na listagem completa (`hasMore=false`). Não houve teste externo de boleto ou cartão nesta etapa.
- Cobrança PIX existente `RECEIVED` previamente confirmada em GET autenticado.

## Pendências antes da liberação
1. Executar um teste de criação de BOLETO **somente no Sandbox e com solicitação estável/idempotente**, conferir linha digitável e status; simular pagamento pelo procedimento oficial e validar webhook.
2. Executar um teste de CREDIT_CARD no Sandbox via fatura hospedada oficial; utilizar apenas dados de teste, confirmar aprovação e recusa e verificar webhook, sem capturar dados de cartão no PVH Saúde.
3. Confirmar elegibilidade da conta para cartão de débito na fatura hospedada; implementar experiência correspondente se oferecida e testar antes de divulgar.
4. Decidir se parcelamento é requisito: o fluxo atual cria cobrança com valor e vencimento, não envia `installmentCount`.
5. Validar idempotência, conciliação financeira, baixa e emissão de carteirinha sem conferir pagamento apenas pela página de retorno.
6. Não liberar Asaas Production: o cliente Production continua bloqueado por política de segurança no código e requer implementação separada, segregação, testes e aceite.

## Estado
**Testes locais de boleto/crédito aprovados. Homologação financeira externa de boleto, crédito e débito ainda pendente.** Produção preservada e sem cobranças novas.
