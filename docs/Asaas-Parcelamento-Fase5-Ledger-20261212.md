# PVH Saúde — Parcelamento Asaas, fase 5: controle individual de parcelas

Data: 12/12/2026. Desenvolvimento local, sem implantação nem pagamentos reais.

## Implementado
- Nova entidade `AsaasParcelaControle` para registrar por parcela o número, valor, pagamento individual Asaas, agrupamento, status, evento de confirmação, estorno e chargeback, com datas próprias.
- Nova migration EF Core `20261212181826_AdicionaControleIndividualParcelasAsaas`: cria **somente** a tabela `AsaasParcelaControle` com chave estrangeira para reserva e índices únicos de cobrança e posição no grupo. Não altera ou remove pagamentos legados.
- Estados do ledger `Pendente`, `Recebida`, `Estornada`, `Chargeback`, com transições explícitas e eventos idempotentes. Eventos diferentes não substituem o identificador original da confirmação.
- Serviço interno `AsaasParcelasControleService` com bloqueio transacional `sp_getapplock`, registro idempotente de grupo conferido e resumo de parcelas recebidas, estornadas e em chargeback.
- O registro de grupo recusa diferenças de quantidade, valor total, numeração, IDs ou reserva preexistente. O registro de evento exige evento da inbox já marcado como conciliado, do mesmo pagamento e mesmo tipo; **não autentica o Asaas por conta própria**.
- A confirmação de apenas uma parcela não gera baixa integral, não altera a adesão e não libera carteirinha. Nem o resumo `TodasRecebidas` faz essa liberação automaticamente.

## Testes
- `--asaas-parcelas-ledger-sql`: migration no SQL Server LocalDB temporário, registro de grupo, repetição idempotente, divergências, evento sem conciliação rejeitado, recebimento parcial, duplicidade, estorno, chargeback e conservação do status da adesão.
- Suíte integrada à regressão Asaas offline; testes executados sem credenciais externas ou POST real.
- Bancos de teste criados com nomes exclusivos e excluídos no encerramento.

## Pendências essenciais
1. Implementar reconciliador real de eventos **individuais** consultando a API autenticada Asaas; validar status, valor, pertencimento ao agrupamento, cliente e referência e, só então, chamar `AplicarEventoConferidoAsync`. O reconciliador atual de cobrança avulsa permanece bloqueado para grupos.
2. Integrar `RegistrarGrupoConferidoAsync` ao resultado do orquestrador supervisionado, após buscar detalhes de todas as parcelas. Ainda não é automático.
3. Definir política aprovada para quitação e elegibilidade da carteirinha, incluindo disputa e estornos posteriores. **Não ativar automaticamente** mesmo que `TodasRecebidas=true`.
4. Testar webhooks reentregues, fora de ordem, pagamentos de grupo inteiro e estornos/chargebacks em Sandbox oficial.
5. Validar sequência de migrations, backup/rollback e regras de taxas antes de qualquer aplicação na VPS de homologação e produção.

## Limites operacionais
- Mudanças publicadas apenas no código. Nenhuma migration executada nos bancos Hostinger.
- O Asaas de Production deve permanecer desligado.
- Nenhuma rota pública ou worker chama o ledger automaticamente nesta fase.
- Não mover nem alterar os arquivos `graphify-out` preexistentes.
