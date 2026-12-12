# PVH Saúde — fase 14: conferência de juros, tarifas, arredondamento e aceite

Data: 12/12/2026. Implementação somente no código local e testes offline, sem alterações na VPS.

## Escopo entregue

- A cotação Asaas parcelada discrimina `ValorJuros`, `ValorTarifas`, `PercentualTarifa`, `TarifaFixa`, `ValorTotal`, parcela uniforme e última parcela. Esses valores derivam exclusivamente da política configurada no servidor, **não** da tarifa real contratada pelo Asaas.
- Para juros ao cliente, a base com juros é arredondada ao centavo usando `MidpointRounding.AwayFromZero` antes do gross-up de eventual tarifa homologada. O total final é arredondado ao centavo, e o ajuste residual ocorre exclusivamente na última parcela.
- Percentuais seguem cultura invariável com ponto decimal; taxas percentuais de juros e de tarifa possuem até quatro casas decimais, e tarifa fixa possui até duas. Formatação ambígua (por exemplo `1,5`) ou precisão excessiva falham sem gerar cotação.
- O repasse das tarifas ao comprador permanece proibido quando a flag de homologação e os valores percentuais/fixos por quantidade não estão configurados. Nenhuma tarifa foi estimada ou importada automaticamente.
- A API de cotação publica a `versaoPolitica`. A UI mostra juros e tarifas separados e só habilita o aceite parcelado se a versão válida e a flag Sandbox de emissão forem publicadas.
- O contrato de emissão da API e do Web inclui `VersaoPoliticaAceita` somente para o parcelado; 1x/PIX/boleto permanecem compatíveis com a chamada anterior.
- O serviço `AsaasCheckoutParceladoPublicoService` exige versão aceita **idêntica** à versão atual da política (comparação ordinal), além do total e da quantidade; recusa versão ausente ou obsoleta antes de cadastrar cliente Asaas, reservar cobrança ou executar POST.
- O banco continua guardando o snapshot imutável de valor total, valor original, quantidade e versão do parcelamento. Reentrada não repete o POST.
- Nenhuma etapa do cálculo, consentimento ou emissão altera a baixa da adesão ou libera carteirinha.

## Exemplos reproduzíveis com política de teste (NÃO tabela contratada do Asaas)

| Proposta | Plano base | Juros | Tarifa repassada | Valor total |
|---|---:|---:|---:|---:|
| Sem juros, taxa a cargo do recebedor, 3x | R$ 100,00 | R$ 0,00 | R$ 0,00 | R$ 100,00 (33,33 + 33,33 + 33,34) |
| 2x, juros 2,5%, sem repasse | R$ 100,00 | R$ 2,50 | R$ 0,00 | R$ 102,50 |
| 2x, juros 2,5%, tarifa homologada em teste de 5% + R$ 1,50 | R$ 100,00 | R$ 2,50 | R$ 6,97 | R$ 109,47 |

A terceira linha é **apenas um exemplo calculado com configuração de teste**. Não presumir que a tarifa real da conta Asaas seja 5% + R$ 1,50, nem ativar o repasse com base nesse exemplo.

## Testes e controles de segurança

- `--asaas-parcelamento`: separação juros/tarifas, gross-up, soma exata, percentuais e tarifas inválidos e regras de opt-in.
- `--asaas-checkout-parcelado-publico-sql`: versão ausente, versão obsoleta, alteração de preço, emissão única, reentrada GET-only, snapshot, status remoto, domínio seguro e não liberação da adesão.
- `--asaas-checkout`: inspeção da UI de aceite, versão de política e discriminação de custos, sem dados de cartão.
- `node --check src/Web/wwwroot/js/carteirinha-checkout.js` para sintaxe; `dotnet build tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release --no-restore` e regressão offline.
- As flags Sandbox permanecem desligadas na Hostinger; produção mantém `Asaas__Enabled=false`.

## Pendências comerciais e operacionais

1. Validar **a tabela contratual real das tarifas da conta Asaas** com o responsável financeiro. Isso não é verificável pelos mocks: o exemplo de teste não pode ser usado como tarifa comercial.
2. Aprovar a versão da política de preços, repasse, comunicação ao consumidor, mínimo de parcela e tratamento das mudanças de cotação. Atualizar a versão sempre que a composição da política comercial mudar.
3. Homologar valores e processamento de cartão parcelado no **Asaas Sandbox real**, com autenticação do pagamento e retorno dos webhooks. Conferir se o arredondamento da última parcela corresponde à documentação oficial.
4. Executar backup, conferir migrations pendentes e implantar em homologação somente após validação controlada e possibilidade de rollback.
5. Definir política de elegibilidade, liberação e suspensão da carteirinha após recebimento, estorno, chargeback e atrasos.

Referências oficiais:
- https://docs.asaas.com/docs/criar-uma-cobranca-parcelada
- https://docs.asaas.com/docs/cobrancas-via-cartao-de-credito
- https://docs.asaas.com/docs/checkout-para-cart%C3%A3o-de-cr%C3%A9dito

## Escopo operacional

Nenhuma cobrança externa criada, nenhuma credencial real consultada, sem deploy ou migration na Hostinger. Arquivos Graphify preexistentes preservados.
