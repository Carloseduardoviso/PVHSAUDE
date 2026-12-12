# PVHSAUDE — Parcelamento Asaas, fase 1 (12/12/2026)

## Entrega implementada no código
- `src/Api/Services/AsaasParcelamentoPolicy.cs`: motor de cotação exclusivamente no Sandbox, com `Asaas:Parcelamento:Enabled=false` por padrão.
- Até 12 parcelas, quantidade máxima e valor mínimo configuráveis, valor integral autoritativo de cada plano e ajuste de centavos na última parcela.
- Condições sem juros ou com tabela comercial de acréscimos explicitamente configurada por quantidade de parcelas. **Esses acréscimos não são automaticamente calculados pelo Asaas**: o projeto precisa definir a regra comercial.
- Responsável pelas tarifas: `Recebedor` (padrão) ou `Comprador` (somente com aprovação explícita e tabela de tarifa percentual + fixa para todas as opções). Com `Comprador`, o backend calcula o gross-up simulado para preservar o valor-base; as taxas reais contratadas e a legalidade do repasse precisam ser confirmadas antes de ligar a flag.
- `GET /api/integracoes/asaas/checkout-publico/parcelamento/opcoes?planoId={guid}`: cotação calculada sobre valor do plano obtido no banco, com rate limiting, não recebe valor do cliente, não cobra nem altera dados e retorna `apenasCotacao=true`, `emissaoParceladaDisponivel=false`.
- Proxy web e prévia no formulário da carteirinha: aparecem somente no checkout de **homologação**, quando o módulo estiver habilitado e a API aceitar a cotação. Não há opção de adquirir parcelado; nenhum `installmentCount` é enviado ao checkout atual.
- Testes `--asaas-parcelamento`: 12 verificações de limites, juros, mínimo, centavos, taxas, fail-closed e isolamento Production. Testes anteriores de PIX/boleto/cartão à vista continuam aplicáveis.

## Configuração segura (somente ambiente de homologação)
Exemplo de nomes de variáveis (nunca salvar credenciais em Git):

```ini
Asaas__Parcelamento__Enabled=false
Asaas__Parcelamento__MaximoParcelas=12
Asaas__Parcelamento__ValorMinimoParcela=5.00
Asaas__Parcelamento__ModoJuros=SemJuros
Asaas__Parcelamento__ResponsavelTaxas=Recebedor
Asaas__Parcelamento__RepasseTaxasHomologado=false
```

Para `ModoJuros=ComJuros`, configurar `Asaas__Parcelamento__JurosPercentuais__2`, `__3` até o limite definido: percentuais totais de acréscimo comercial por opção, **não taxas mensais compostas**. Para `ResponsavelTaxas=Comprador`, exigem-se `RepasseTaxasHomologado=true` e `TarifaPercentual__N` + `TarifaFixa__N` homologadas para N=1..MaximoParcelas. A ausência de qualquer tarifa exigida impede cotação.

## Como o Asaas calcula parcelas
Documentação oficial: ao criar uma cobrança parcelada via POST `/v3/payments`, enviar `installmentCount` e **somente um** entre `totalValue` e `installmentValue` (não incluir `value` no cenário parcelado). Com `totalValue`, o Asaas calcula as parcelas e arredondamento da última; a determinação do preço final com juros e das tarifas continua sendo responsabilidade da política comercial do PVH Saúde.
- https://docs.asaas.com/docs/criar-uma-cobranca-parcelada
- https://docs.asaas.com/reference/criar-nova-cobranca
- https://docs.asaas.com/docs/checkout-para-cart%C3%A3o-de-cr%C3%A9dito

## Etapas restantes — NÃO implantadas nesta entrega
1. Painel administrativo com persistência em SQL e autorização específica para modificar limites, preço, taxas e políticas comerciais; validar aprovação jurídica/financeira dos acréscimos.
2. Persistir no pedido/registro Asaas o número de parcelas, preço final, tarifa e versão da política antes de qualquer POST, incluindo mudança de preço e concorrência.
3. Adaptar emissão parcelada Sandbox, payload oficial `installmentCount` + `totalValue`, reconciliação por referência estável e link de pagamento hospedado; homologar bandeiras, aprovação, recusa e estorno.
4. Monitorar todas as parcelas, taxa efetiva, liquidação, antecipações, estornos parciais/totais, chargebacks e reentregas idempotentes. Nunca liberar carteirinha por página de retorno ou simples criação da cobrança.
5. Validar ambiente Production com cliente e credenciais segregados, migrations e backup/restauração; manter `Asaas__Enabled=false` até aceite formal.

## Estado de segurança
**Esta entrega é cotação e estrutura de cálculo, não habilitação de cobrança parcelada.** Sem deploy para VPS, sem migration SQL e sem novos pagamentos. Não confundir com a homologação existente do boleto e PIX.
