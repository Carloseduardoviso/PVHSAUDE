# Integracao futura de pagamentos - Asaas

Estado atual: desabilitada. Nenhum cliente HTTP, webhook publico ou credencial configurado.
O registro manual de pagamentos permanece independente.

## Requisitos antes de habilitar
- Confirmar contrato atual da API Asaas e autenticar apenas em Sandbox inicialmente.
- Guardar chaves e segredo de webhook fora do Git, em configuracao protegida.
- Persistir vinculo unico entre cliente externo, mensalidade e cobranca externa.
- Implementar outbox e reconciliacao para evitar duplicidade em falhas de rede.
- Validar autenticidade do webhook, deduplicar eventos e conferir valor, moeda e referencia.
- Confirmar estado da cobranca no provedor antes de registrar baixa.
- Reutilizar regras financeiras e transacoes locais; nunca alterar status cadastral diretamente.
- Tratar estornos, pagamentos parciais, divergencias e eventos fora de ordem.
- Homologar PIX, boleto e cartao sem armazenar dados de cartao.
- Exigir autorizacao explicita para ativacao em producao.

A interface IProvedorCobrancaExterna e o adaptador desabilitado nao realizam chamadas externas.

## Etapa 01.01 — Auditoria e cliente de consulta Sandbox (05/12/2026)

- O financeiro existente possui `IProvedorCobrancaExterna`; `ProvedorCobrancaDesabilitado` continua como implementação ativa. Nenhum fluxo de pagamento atual chama o Asaas.
- Criado `AsaasSandboxConsultaClient` na API, registrado via HttpClient, somente para `GET /v3/payments/{id}`. Não cria clientes ou cobranças, não registra baixas e não recebe webhooks.
- Proteções: desabilitado por padrão; exige `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`, `Asaas:ApiKey` preenchido, URL fixa `https://api-sandbox.asaas.com/v3/`, HTTPS, identificador validado, headers oficiais `access_token` e `User-Agent`.
- As configurações são fornecidas por user-secrets, variáveis de ambiente ou um cofre de segredos; **nunca adicionar credenciais ao Git**. Exemplo de nomes: `Asaas__Enabled`, `Asaas__Environment`, `Asaas__ApiKey`. Não habilitar antes de configurar a conta Sandbox.
- Para testar sem rede e sem credenciais: `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas` (HttpMessageHandler simulado).
- Documentação oficial consultada: https://docs.asaas.com/docs/sandbox ; https://docs.asaas.com/docs/autentica%C3%A7%C3%A3o-1 ; https://docs.asaas.com/docs/receba-eventos-do-asaas-no-seu-endpoint-de-webhook ; https://docs.asaas.com/docs/retries-and-idempotency

### Pendências obrigatórias antes da primeira cobrança

1. Persistir cliente externo, cobrança externa e `SolicitacaoId` com índices únicos no banco; impedir duplicidade por concorrência e falha de rede.
2. Persistir outbox de cobranças e reconciliar pelo `externalReference` antes de repetir uma criação. Um timeout pode ocorrer mesmo depois de a cobrança ter sido criada.
3. Implementar webhook com segredo próprio (`asaas-access-token`, diferente da API key), tabela de eventos com `id` único, confirmação de estado no Asaas e processamento transacional/idempotente.
4. Definir responsável financeiro por contrato e dependentes, regras de mensal/trimestral/anual e vínculo com mensalidade antes de ativar Pix/boleto/cartão.
5. Homologar todo o fluxo no Sandbox; para produção é necessária liberação expressa, credencial separada, backup e aprovação.
