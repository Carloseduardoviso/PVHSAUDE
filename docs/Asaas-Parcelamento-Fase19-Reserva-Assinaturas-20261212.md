# PVH Saúde — Fase 19: reserva persistente e controle de rascunhos de assinatura Asaas

Data: 12/12/2026. Fase local C#/SQL, sem comunicação de escrita com Asaas e sem deploy Hostinger.

## Concluído

- Entidade `AsaasAssinaturaControle` com contrato, referência externa determinística `pvh-sub-{contratoId:N}`, cliente Asaas Sandbox, ciclo, valor, primeiro vencimento, estado, ID externo opcional, datas e auditoria de cancelamento.
- Estados de domínio: `Preparada`, `ReconciliacaoPendente`, `Vinculada` e `CanceladaLocalmente`. Uma tentativa remota já preparada não pode ser repetida nem cancelada localmente; exige reconciliação autenticada e procedimento supervisionado. ID Asaas vinculado não pode ser substituído.
- EF Core configura tabela SQL com índice único em `ContratoId`, `ReferenciaExterna` e `AssinaturaAsaasId` não nulo; FK de contrato com exclusão restrita; `check constraints` de ambiente, ciclo, valor e estados.
- Migration `20261212201230_AdicionaIntencaoAssinaturaAsaasSandbox` contém somente `CreateTable(AsaasAssinaturaControle)` e 3 índices; ainda **não aplicada** nos bancos da Hostinger.
- Serviço `AsaasAssinaturaReservaService`: reserva durável e idempotente com transação SQL `Serializable` e `sp_getapplock` por contrato, após conferir a prévia comercial da fase 18. Reentrada retorna a mesma intenção, sem criar nova referência. Cancelamento do rascunho exige responsável GUID e justificativa de 12–500 caracteres, transação e gravação da auditoria.
- Opt-in independente `Asaas:Sandbox:RecurringReservationEnabled` requer a flag `Asaas:Sandbox:RecurringReviewEnabled`, `Asaas:Enabled=true` e `Asaas:Environment=Sandbox`. Ambos desligados por padrão na VPS.
- Endpoints administrativos `POST /api/integracoes/asaas/admin/assinaturas/contratos/{contratoId}/preparar` e `POST .../{contratoId}/cancelar-rascunho`: administrador, permissão Financeiro, GUID autenticado, rate limiter e validações; sem operação remota.
- A prévia da fase 18 foi atualizada para sinalizar `AssinaturaLocalPreexistente` mesmo quando a assinatura foi cancelada, impedindo criar outra por reentrada.

## Validação

- Suíte `--asaas-assinaturas-reserva-sql`: 21 verificações SQL LocalDB sobre flags, reserva e reentrada, travas administrativas, cancelamento auditado, assinatura potencialmente remota, vínculo de ID remoto, produção bloqueada e nenhum pagamento/baixa gerado.
- Adicionada ao runner C# `--asaas-regressao-offline`, sem invocar PowerShell.
- A migration foi inspecionada; não possui alteração de tabelas existentes nem `ALTER/DROP` de colunas legadas.
- **Nenhuma assinatura remota foi criada, atualizada ou cancelada.**

## Escopo ainda pendente

1. Cliente GET autenticado do Asaas para encontrar assinatura por referência e conferir ID, customer, cycle, value, nextDueDate antes de completar reconciliação de tentativa remota.
2. Implementar com segurança a criação da assinatura em Sandbox após autorização comercial, impedindo um segundo POST em qualquer cenário incerto.
3. Cancelamento remoto supervisionado via API Asaas, com trilha de prova da baixa e das cobranças associadas. Cancelar rascunho local não cancela assinatura real.
4. Associar cada cobrança criada pela assinatura à mensalidade e competência corretas, prevenindo dupla cobrança avulsa e validando webhooks separadamente.
5. Homologar assinatura, revisão, cancelamento, eventos financeiros e reentrada em Sandbox oficial; depois revisar backup/restore, migrations e políticas antes do deploy.
6. Segregação Production: permanece desativada. Em homologação, escrita financeira e checkout continuam desligados.

## Operação da VPS

Consulta read-only confirmou API/Web/Caddy/SQL de produção e API/Web de homologação em `healthy`. `Asaas__Enabled=false` na produção e `Asaas__SandboxWritesEnabled=false`, `Asaas__SandboxCheckoutEnabled=false`, `Asaas__SandboxFinancialPostingEnabled=false` na homologação. Nenhuma migração ou deploy foi executado.

Arquivos Graphify preexistentes preservados.
