# Integracao futura de pagamentos - Asaas

Estado atual: integração de pagamentos desabilitada. Existe cliente HTTP de consulta somente leitura em Sandbox, sem chave configurada, sem criacao de cobrancas, sem webhook publico e sem movimentacao real.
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

## Etapa 01.02 - Estrutura persistente para integracao (05/12/2026)

- Criadas entidades `AsaasClienteVinculo` (responsavel financeiro), `AsaasCobrancaVinculo` (intencao persistente de cobranca) e `AsaasEventoWebhook` (deduplicacao futura de eventos).
- Criados mapeamentos SQL Server com chaves estrangeiras RESTRICT, indices unicos por cliente, solicitacao, mensalidade, intencao e cobranca externa. Eventos usam `EventoId` como chave primaria.
- `ReferenciaExterna` e deterministica por `SolicitacaoId` (`pvh-` + GUID sem separadores), permitindo buscar/reconciliar uma operacao antes de tentar repeti-la.
- Estado `ReconciliacaoPendente` representa resultado incerto, como timeout apos possivel criacao no Asaas. Nenhuma chamada de criacao de cobrancas foi habilitada.
- Migration criada: `20261205154924_IntegracaoAsaasEstrutura`, contendo somente as 3 novas tabelas e seus indices/constraints. **Migration NAO aplicada a nenhum banco**, especialmente nao aplicada em producao.
- Validacoes locais: `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas` aprovou 25 verificacoes; `dotnet build PVHSAUDE.slnx -c Release --no-restore -v quiet` concluiu sem erros e avisos. Testes de modelo EF nao conectam ao banco.
- A conta Asaas apresentada pelo responsavel e de producao. A plataforma exige **conta e chave separadas no Sandbox** para teste (https://sandbox.asaas.com/). Nenhuma credencial foi coletada.
- **Pendente antes de liberar cobrancas**: servico de criacao de clientes e cobrancas, outbox transacional, reconciliacao automatica, webhook autenticado com confirmacao de status e baixa financeira idempotente, testes SQL integrados com migrations em banco isolado, e aprovacao operacional.
