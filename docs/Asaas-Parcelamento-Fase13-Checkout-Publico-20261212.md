# PVH Saúde — Fase 13: checkout público com cartão parcelado (Sandbox)

Data: 12/12/2026. Alterações locais e GitHub, sem alteração do ambiente Hostinger.

## Implementação

- Seleção de 1x (cobrança à vista existente) ou 2–12x no checkout público de carteirinha, com valor e última parcela exibidos antes da contratação. A UI exige aceite explícito para 2–12x antes de registrar o pedido.
- A cotação é gerada pela API a partir do valor do plano armazenado em SQL. **O browser não determina o valor cobrado**: envia quantidade e total aceito, e a API compara ambos com a política de juros/tarifas vigente no servidor. Divergência aborta antes de reserva ou POST.
- O pagamento à vista em 1x sempre usa o preço-base da cobrança avulsa; eventuais taxas configuradas apenas na política de parcelamento não modificam silenciosamente a cobrança à vista.
- Novo serviço `AsaasCheckoutParceladoPublicoService` para emissão autorizada, com preço recalculado, versão da política obrigatória e reserva SQL imutável, cadastro idempotente de cliente Asaas, orquestração com GET prévio e **no máximo um POST para criar o agrupamento**. Reentrada conciliada exclusivamente via GET.
- O `AsaasCheckoutPublicoService` mantém o fluxo antigo PIX, boleto, crédito à vista e aceita quantidade/valor somente para o parcelado. A consulta remota identifica o grupo, valida todos os IDs, valores, cliente, meio, referência e primeiro pagamento antes de expor uma URL hospedada em `sandbox.asaas.com/i/...`.
- A resposta pública expõe o valor total contratado, quantidade e valor original, mas nunca número de cartão, CPF, dados do cliente, credenciais ou identificadores privados do ledger.
- Nenhum fluxo de emissão provoca baixa da adesão, emissão de contrato ou liberação automática de carteirinha.

## Feature flags (TODAS desligadas por padrão)

- `Asaas:Enabled=true`, `Asaas:Environment=Sandbox` e chave Sandbox válida.
- `Asaas:SandboxWritesEnabled=true`, `Asaas:SandboxCheckoutEnabled=true`, `Asaas:SandboxPublicCheckoutEnabled=true`.
- `Asaas:Parcelamento:Enabled=true`, `Asaas:Parcelamento:EmissaoSandboxEnabled=true`, `Asaas:Parcelamento:PublicCheckoutSandboxEnabled=true`.
- `Asaas:Parcelamento:VersaoPolitica` não vazia, até 80 caracteres. Configuração efetiva de juros e repasse de taxas precisa estar homologada.
- Nenhuma dessas flags foi ligada na VPS; produção permanece `Asaas__Enabled=false`.

## Testes

- Nova suíte `--asaas-checkout-parcelado-publico-sql`: SQL LocalDB isolado + HTTP mock, valor/quantidade adulterados, flags desabilitadas, contrato legado à vista, emissão 3x, payload oficial `installmentCount+totalValue`, ledger persistido, reentrada GET sem POST duplicado, URL oficial/URL maliciosa/status recebido e ausência de baixa financeira.
- Verificações estáticas da UI `--asaas-checkout` foram adicionadas à regressão geral, incluindo aceite e token CSRF.
- Compilação .NET Release e validação de sintaxe JavaScript via Node.
- O teste de emissão usa apenas Asaas simulado; **não foi realizado pagamento real de teste nem homologação operacional com cartão**.

## Questões pendentes para conclusão

1. Homologar manualmente o parcelamento de cartão no Asaas Sandbox, confirmando que a `invoiceUrl` da primeira cobrança abre a experiência adequada para pagamento do grupo e verificando todos os webhooks individuais.
2. Revisar e aprovar a tabela de juros/tarifas, texto de consentimento e regras de negócio para cobrança em parcelas.
3. Implementar fluxo de liberação/suspensão de carteirinha coerente com pagamentos, estorno, chargeback e inadimplência.
4. Revisar credenciais legadas, migrations SQL, backup e rollback antes de qualquer deploy da homologação.
5. Somente após homologação completa, avaliar ativação Production com credenciais segregadas e autorização explícita.

## Referências da integração

- https://docs.asaas.com/reference/criar-nova-cobranca
- https://docs.asaas.com/docs/criar-uma-cobranca-parcelada
- https://docs.asaas.com/docs/cobrancas-via-cartao-de-credito

Os arquivos `graphify-out` preexistentes não foram modificados intencionalmente nem incluídos no commit.
