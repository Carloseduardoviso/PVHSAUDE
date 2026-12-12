# PVHSAUDE — Preflight para homologação externa de boleto e cartão (12/12/2026)

## Resultado verificado
- VPS de produção (`/opt/pvhsaude`): API, Web, Caddy e SQL Server saudáveis.
- VPS de homologação (`/root/pvhsaude-homologacao`): API e Web saudáveis; `Asaas__Environment=Sandbox`, `Asaas__Enabled=true`.
- Homologação: `Asaas__SandboxWritesEnabled=false`, `Asaas__SandboxCheckoutEnabled=false`, `Asaas__SandboxPublicCheckoutEnabled=false` e `Asaas__SandboxFinancialPostingEnabled=false`. **Não alterar essas flags inadvertidamente**.
- `scripts/Testar-Homologacao-Asaas.ps1 -ExigirCredenciais`: confirmou chave Sandbox no computador e bloqueio de emissão. Nenhum POST ao Asaas.
- Testes offline do repositório (etapa anterior): `--asaas-meios` 34 PASS e `--asaas-checkout-publico` 40 PASS, build zero erros.
- Última consulta GET da conta Sandbox: duas cobranças PIX, nenhuma BOLETO ou CREDIT_CARD. Os testes de boleto/crédito permanecem exclusivamente offline.

## Plano de teste seguro antes de qualquer escrita
1. Confirmar backups verificáveis e restauração em ambiente isolado, identidade do banco `PVHSAUDE_HOMOLOGACAO`, a conta Sandbox, flags financeiras e registros já vinculados.
2. Identificar ou criar uma única solicitação de teste com identidade autorizada e chave de idempotência persistida; reconciliar via GET `externalReference` antes de cada POST. Nunca repetir POST após timeout sem conciliar.
3. Durante janela controlada, habilitar apenas gates necessários de Sandbox de escrita/checkout nas instâncias de homologação, depois de revisar o Compose específico. Não afetar o Compose de produção ou credenciais reais.
4. BOLETO: emitir somente uma cobrança Sandbox, confirmar status por GET, obter linha digitável oficial e conferir DV. Simular liquidação somente pelo procedimento oficial `POST /v3/sandbox/payment/{id}/confirm` para pagamento de teste e auditar webhook. Nunca usar um boleto real.
5. CREDIT_CARD: emitir uma cobrança Sandbox `billingType=CREDIT_CARD`, abrir somente fatura HTTPS oficial, utilizar dados fictícios de cartão fornecidos pelo Asaas e testar cenários aprovado e recusado sem receber dados de cartão no PVH Saúde.
6. Conferir idempotência, integridade, webhooks, conciliação e ausência de baixa financeira automática, e restaurar os gates inicialmente desligados ao finalizar testes.
7. DEBIT_CARD: o código PVH Saúde não oferece `DEBIT_CARD`; validar disponibilização na fatura hospedada e exigências de conta antes de implementar ou anunciar.
8. Parcelamento de crédito não está disponível no fluxo atual da aplicação; requer escopo e testes próprios.

## Referência oficial
- https://docs.asaas.com/docs/sandbox
- https://docs.asaas.com/reference/confirmar-pagamento
- https://docs.asaas.com/docs/cobrancas-via-cartao-de-credito

## Limite de segurança / aceite
Nesta etapa, a homologação financeira externa **não foi executada**. A alteração temporária de gates e o POST de cobrança Sandbox precisam de janela específica, identidade de pagador de teste e revisão do plano de reversão. Produção deve permanecer bloqueada (`Asaas__Enabled=false`).
