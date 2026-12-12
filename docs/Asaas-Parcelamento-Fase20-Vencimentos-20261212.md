# PVH Saúde — fase 20: vencimentos individuais das parcelas Asaas Sandbox

Data: 12/12/2026. Desenvolvimento local em **C#/.NET 10 e Entity Framework Core**. Não foi realizado deploy nem atualização SQL na Hostinger.

## Premissa confirmada pela documentação do Asaas

`dueDate` é um atributo da cobrança individual `GET /v3/payments/{id}` (data civil no formato `yyyy-MM-dd`). Uma compra parcelada contém pagamentos identificados por IDs próprios; o vencimento da primeira cobrança não comprova a data das demais. Para evitar cobranças duplicadas ou inadimplência incorreta, a conferência tem que validar cada pagamento.

Referências:
- https://docs.asaas.com/reference/recuperar-uma-unica-cobranca
- https://docs.asaas.com/docs/criar-uma-cobranca-parcelada
- https://docs.asaas.com/docs/payments-overview

## Implementação em C#

1. `AsaasParcelaControle` inclui `VencimentoConferido`, `StatusRemotoConferido`, `ConferidoEmUtc`, atualizados somente após reconciliação autenticada de cada parcela. O histórico de evento de baixa/estorno/chargeback não é modificado por esta consulta. A data conferida é imutável nesta fase: uma mudança no Asaas exige revisão supervisionada, não sobrescrita silenciosa.
2. `AsaasSandboxOperacoesClient.ConsultarParcelaAsync` extrai opcionalmente `dueDate` como `DateTime` validado por formato exato e limites de ano; respostas antigas sem este campo permanecem válidas para os demais fluxos, mas a conferência de vencimento as rejeita.
3. `AsaasParcelasVencimentosService` exige `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`, chave Sandbox válida e opt-in `Asaas:Parcelamento:DueDateReviewSandboxEnabled=true` (por padrão false).
4. A conferência consulta cada pagamento até 12 parcelas via **GET autenticado** e confere ID, grupo, número, valor exato, cliente, meio `CREDIT_CARD` e `externalReference` com o ledger SQL. Se qualquer uma divergir, **nenhum snapshot do lote é salvo**. Somente após todos os GETs válidos executa transação SQL e `sp_getapplock` compartilhado com o conciliador, evitando escrita parcial e concorrência. Se outra conferência atualizar o snapshot depois do início dos GETs, a atualização antiga é rejeitada, evitando sobrescrita por resposta desatualizada.
5. A API administrativa acrescenta `POST /api/integracoes/asaas/admin/parcelas/{vinculoId}/conferir-vencimentos`, protegida por Administrador e permissão Financeiro, GUID de usuário, rate limiter e opt-in. É um comando de conferência que só grava o snapshot local, sem chamar operações remotas de escrita.
6. A prévia de risco `AsaasParcelasRiscoCarteirinhaService` agora distingue `AtrasoConferidoSobRevisao` de `ParcelasPendentesSemProvaDeAtraso`. Atraso só é sinalizado quando a parcela local continua pendente, tem vencimento individual **anterior ao dia civil de Porto Velho**, status Asaas `OVERDUE`, e conferência concluída em até 24 horas; inconsistência no ledger impede essa classificação.
7. `SuspensaoAutomaticaAutorizada=false`, `ReativacaoAutomaticaAutorizada=false`, `LiberacaoAutomaticaAutorizada=false`. A classificação nunca suspende uma carteirinha ou realiza baixa financeira.

## Migration

`20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas` adiciona exclusivamente três colunas opcionais na tabela existente `AsaasParcelaControle`: data civil, status e instante UTC da conferência. Pode ser revertida via `Down`; antes de implantar, validar backup/restore e migrations pendentes no ambiente remoto.

## Testes

- Nova suíte `--asaas-parcelas-vencimentos-sql`: SQL LocalDB isolado, fake HTTP, 22 verificações de flags, datas individuais, falta de data, divergência de valor/cliente, atomicidade de lote, status vencido/reconciliação, mudança de vencimento, idempotência, concorrência de GETs, bloqueio Production e nenhuma escrita financeira.
- Suíte `--asaas-parcelas-admin-sql` ampliada para autorização, opt-in, GUID inválido e inexistência de vínculo.
- Adicionada ao runner **exclusivamente C#** `--asaas-regressao-offline`; não executar `.ps1`.

## Limites e próximos passos

- Como o Asaas permite alterar o vencimento de uma cobrança, mudanças de `dueDate` precisam de trilha auditável separada e política de atualização antes de automatizar a inadimplência.
- Formalizar prazo de tolerância, comunicações e critérios jurídicos/contratuais para eventual suspensão.
- Testar via Asaas Sandbox verdadeiro: pagamentos vencidos, alteração de vencimento, recebimento tardio e eventos em ordem invertida. Nenhum teste local substitui essa homologação.
- A migration permanece **somente local**, sem execução nos bancos da Hostinger. A produção Asaas segue desligada e o Sandbox de homologação não pode realizar writes.
- Arquivos `graphify-out` preexistentes não integram o commit.
