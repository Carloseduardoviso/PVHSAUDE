# PVH Saúde — Parcelamento Asaas, fase 2: contrato seguro de emissão (12/12/2026)

## Entrega desta etapa

O código passou a dispor do contrato `AsaasParcelamentoEmissao` e do preparador `AsaasParcelamentoEmissaoPolicy`, exclusivamente para **Sandbox**, em `src/Api/Services/AsaasParcelamentoEmissaoPolicy.cs`.

A operação **não é invocada por rotas públicas, jobs ou workers**, não envia HTTP, não realiza migrations e não habilita cobranças. Ela prepara e valida em memória o conteúdo que será utilizado somente após a fase de persistência e reconciliação.

### Validações incluídas

- Exige `Asaas:Parcelamento:Enabled=true` e opt-in **separado** `Asaas:Parcelamento:EmissaoSandboxEnabled=true`, além de ambiente Sandbox, Asaas ativado, flags Sandbox de escrita e checkout e chave Sandbox válida.
- Apenas modalidade `CREDIT_CARD` e de **2 a 12 parcelas** para este checkout de adesão; uma parcela continua no contrato avulso com `value`.
- Calcula o valor total a partir do preço **autoritativo do banco** e de `AsaasParcelamentoPolicy` (juros, mínimo e tarifas homologadas).
- Exige referência externa persistida no formato `pvh-{guid N}`, ID de cliente Asaas seguro e vencimento até 30 dias.
- Serializa JSON com `customer`, `billingType`, `installmentCount`, `totalValue`, `dueDate` e `externalReference`, sem campo `value` ou `installmentValue` e sem dados de cartão.
- Mantém a validação e emissão existentes de PIX, boleto e cartão avulso intactas. Nenhuma modalidade é ativada em produção.

## Evidências de testes

- Build `Usuario.FormTests` Release: zero erros e avisos.
- `--asaas-parcelamento`: 12 verificações da política + 13 verificações de contrato, segurança, payload e bloqueios, todas aprovadas (25).
- `--asaas-meios`: 34 verificações aprovadas.
- `--asaas-checkout-publico`: 40 verificações aprovadas.
- Zero solicitações ou pagamentos criados pelos testes desta etapa.

## Contrato Asaas atual

A documentação oficial de `POST /v3/payments` exige `installmentCount` com apenas **um** de `totalValue` ou `installmentValue` para parcelados. A resposta pode conter o identificador do agrupamento de parcelas; cada parcela segue ciclo de vida próprio. Para pagamentos avulsos, usar somente `value`.

Fontes: https://docs.asaas.com/docs/criar-uma-cobranca-parcelada e https://docs.asaas.com/reference/criar-nova-cobranca

## Próxima integração obrigatória

1. Migrar o modelo do banco **de homologação** para persistir seleção, valor original/final, tabela e versão da regra, ID do agrupamento, referência idempotente e status antes de qualquer POST. A estratégia deve preservar registros antigos; backup e migração somente após revisão.
2. Adaptar a reserva e o orquestrador para comparar quantidade e total ao buscar por `externalReference`, guardar o ID de parcelamento e impedir divergência/duplicação após timeout.
3. Integrar a seleção do comprador e o aceite de preço final no checkout. O frontend atual **somente simula**; nunca deve permitir que quantidade enviada substitua o preço do banco.
4. Adaptar baixa/conciliação para ciclos de todas as parcelas, recebimento real, liquidações parciais, reembolso e chargeback. Não liberar carteirinha por abrir o link ou pagar só uma parcela sem regra contratual explícita.
5. Homologar a emissão e o recebimento integral no Asaas Sandbox com cartões fictícios, documentação de taxas e responsável pelos custos; somente depois avaliar cliente Production segregado.

## Segurança operacional

A VPS da Hostinger, o SQL principal e os containers não foram alterados nesta etapa. A integração Asaas Production continua desabilitada; a flag nova também permanece ausente/desligada por padrão.
