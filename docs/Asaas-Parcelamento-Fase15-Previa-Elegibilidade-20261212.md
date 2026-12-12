# PVH Saúde — Fase 15: prévia de elegibilidade da carteirinha (Asaas Sandbox)

Data: 12/12/2026. Código local, sem alteração financeira automática, sem deploy Hostinger.

## Entregue

- Novo serviço `AsaasParcelasElegibilidadeService` para avaliar um agrupamento de cartão parcelado no SQL local sem alterar qualquer entidade.
- A prévia valida reserva `CREDIT_CARD` criada no Sandbox, de 2 a 12 parcelas, versão de política imutável, grupo vinculado e adesão existente.
- Confere integridade do ledger: quantidade, sequência 1 a N, IDs individuais distintos, valor original da adesão, valor contratado, soma dos valores individuais e precisão de centavos.
- Confere coerência do estado financeiro de cada parcela com seus eventos anteriores, separando recebimentos, estornos e chargebacks.
- A avaliação devolve motivo estruturado: `LedgerIncompletoOuDivergente`, `EventosInconsistentes`, `Chargeback`, `Estorno`, `AdesaoForaDaEtapaDePagamento`, `PagamentoParcialOuPendente` ou `QuitacaoAguardandoPoliticaAprovada`.
- Novo endpoint administrativo `GET /api/integracoes/asaas/admin/parcelas/{vinculoId}/elegibilidade` com Administrador + permissão Financeiro, identidade GUID, rate limiter já existente e flag exclusiva `Asaas:Parcelamento:EligibilityPreviewSandboxEnabled` (false por padrão).
- **A liberação automática de carteirinha permanece permanentemente falsa nesta etapa**, inclusive quando a soma das parcelas recebidas for igual ao valor total. A política financeira/comercial de ativação ainda requer aprovação e homologação oficial.
- Nenhuma baixa, alteração na adesão, contrato ou beneficiário é executada; nenhuma chamada HTTP ao Asaas é feita na prévia.

## Testes

- Nova suíte `--asaas-parcelas-elegibilidade-sql`: SQL LocalDB temporário, flag desligada, grupo ausente, ledger incompleto, parcelas pendentes, recebimento parcial, estorno, chargeback, quitação integral informativa, ausência de baixa financeira e bloqueio Production.
- Suíte de API administrativa ampliada com controles de opt-in, GUID vazio e grupo inexistente.
- Incluída na regressão Asaas offline.
- Não há migration nova nesta etapa.

## Restrições para ativação real

1. Aprovação explícita da política de elegibilidade (quitação integral ou critério formal equivalente) e de revogação da carteirinha por estorno, chargeback, inadimplência e cancelamento.
2. Prova de conciliação oficial Asaas Sandbox e validação do identificador de pagamento de todas as parcelas.
3. Implementação separada da baixa financeira integral e eventual ativação de carteirinha, com auditoria transacional e recuperação após falhas.
4. Homologação real, migrations e backup/restore isolado antes de aplicar na VPS de homologação.
5. Segregação Production: Asaas real permanece desativado, não há cliente Production ativo.

**Esta fase não autoriza habilitar pagamentos ou emitir carteirinhas.**
