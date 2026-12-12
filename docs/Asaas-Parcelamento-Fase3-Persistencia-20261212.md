# PVH Saúde — Parcelamento Asaas: fase 3, reserva e persistência (12/12/2026)

## Entregue nesta etapa

- Extensão de `AsaasCobrancaVinculo`: quantidade de parcelas (padrão 1), valor original, valor final (`Valor` existente), versão da política de preços e identificador do grupo de parcelamento no Asaas, inicialmente nulo.
- A proposta de parcelamento só pode ser fixada em `CREDIT_CARD`, entre 2 e 12 parcelas, antes da primeira tentativa. Não é possível modificar parcelas ou o preço após a definição da proposta ou substituir o ID do agrupamento remoto.
- `AsaasCobrancaReservaStore.ReservarParcelamentoAdesaoAsync` mantém a exclusão mútua por adesão no SQL Server, obtém o valor **do banco**, calcula o total pela política de parcelamento, grava a reserva antes de qualquer HTTP e reutiliza uma reserva idêntica. Divergências de quantidade, política, valor ou vencimento são recusadas.
- Bloqueio explícito em `AsaasCobrancaReservaStore.PrepararAsync`: uma reserva de 2–12 parcelas **não pode** seguir para o orquestrador de cobrança avulsa. Esse fluxo não é habilitado até a implementação segura do processamento das parcelas.
- Migration EF Core `20261212171220_AdicionaSnapshotParcelasAsaas20261212`: quatro colunas em `AsaasCobrancaVinculo`, índice único filtrado por `ParcelamentoAsaasId` e atualização de `ValorOriginal=Valor` nos registros legados avulsos. Mantém o histórico e as referências de cobranças existentes.
- Correção da migration gerada para impedir recriação de `AsaasWebhookDecisaoAuditoria`, já coberta pela migration anterior. O SQL final foi revisado: exclusivamente quatro `ALTER TABLE ADD`, atualização dos legados e o índice único. Não há DDL de webhook nem exclusão de dados.

## Testes executados

- Compilação Release da solução e testes: 0 erros, 0 avisos.
- Testes de parcelamento e payload: 25 verificações aprovadas.
- Testes específicos de persistência SQL local: 13 verificações aprovadas, incluindo aplicação da migration em banco temporário, gravação e releitura, idempotência, divergências e bloqueio do fluxo avulso. Banco local de teste excluído ao final.
- Checkout SQL atual: 22 verificações aprovadas (mecanismo de reserva e não duplicidade).
- Testes de meios de pagamento: 34 verificações aprovadas.
- Não foram executadas novas cobranças nem chamadas POST ao Asaas nesta etapa.

## Limites e próximos passos

Esta etapa **não** envia `installmentCount` nem `totalValue` à API Asaas e **não** modifica o checkout público para contratar parcelado. Ainda faltam: aceite de valor final, conexão da reserva à futura emissão de parcelamento, conciliação de identificadores e parcelas, persistência da tabela de taxas aprovada, tratamento de reembolsos e chargebacks, testes completos no Sandbox e definição das regras de liberação da carteirinha.

O banco principal de produção e o banco remoto de homologação **não receberam essa migration**. Nenhum deploy, alteração de flags, reinício de containers, ou alteração de VPS foi efetuado. Planejar backup/restauração e revisão de sequência de migrations antes de aplicar no servidor.

## Segurança

- `Asaas__Enabled=false` em Production permanece como requisito de liberação.
- A nova reserva exige os opt-ins Sandbox de escrita, checkout e emissão parcelada, além de chave válida.
- Os arquivos `graphify-out` preexistentes foram preservados e não integram esta entrega.
