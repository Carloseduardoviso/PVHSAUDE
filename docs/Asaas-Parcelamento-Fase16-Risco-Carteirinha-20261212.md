# PVH Saúde — fase 16: prévia de risco da carteirinha por parcelas Asaas

Data: 12/12/2026. Implementação Sandbox somente leitura, sem deploy nem alteração de cadastro financeiro.

## Implementado
- `AsaasParcelasRiscoCarteirinhaService`: classificação de risco a partir da prévia de elegibilidade e do ledger SQL local de parcelas; sem alterar contrato, adesão, beneficiário ou carteirinha.
- Gate separado `Asaas:Parcelamento:CardRiskPreviewSandboxEnabled` exige também `Asaas:Parcelamento:EligibilityPreviewSandboxEnabled`, `Asaas:Enabled=true` e ambiente `Sandbox`; as flags permanecem desligadas por padrão.
- Endpoint `GET /api/integracoes/asaas/admin/parcelas/{vinculoId}/risco-carteirinha` protegido por Administrador e permissão Financeiro, identity GUID válido, rate limit e flags independentes.
- Classificações informativas: `RevisaoDeIntegridade`, `BloqueioPreventivoSugeridoChargeback`, `BloqueioPreventivoSugeridoEstorno`, `QuitacaoSobRevisao`, `PagamentoParcialSobRevisao`, `ParcelasPendentesSemProvaDeAtraso` e `RevisaoManual`. A revisão de chargeback prevalece sobre estorno.
- Não há data de vencimento individual persistida no ledger existente: portanto, o vencimento da primeira cobrança **não comprova inadimplência das parcelas seguintes**. `AtrasoComprovado=false` até termos vencimentos conferidos por GET autenticado e política aprovada.
- `SuspensaoAutomaticaAutorizada=false`, `ReativacaoAutomaticaAutorizada=false` e `LiberacaoAutomaticaAutorizada=false`, inclusive após a quitação. Não foi criada nenhuma rota de escrita ou worker.
- Nenhum lançamento financeiro, mudança de estado de adesão ou suspensão física de carteirinha ocorre.

## Validação
- Suíte `--asaas-parcelas-risco-carteirinha-sql` com banco LocalDB temporário e cenários de grupo sem ledger, vencimento da primeira cobrança no passado, parcela parcialmente recebida, estorno, chargeback, travas de escrita e bloqueio Production.
- Suíte `--asaas-parcelas-admin-sql` ampliada com testes de opt-in e validação de identificador de vínculo.
- A suíte de regressão Asaas offline também passa a executar a nova verificação.
- Sem credenciais Asaas reais, sem transações, migrations ou deploy na Hostinger.

## Critérios que permanecem abertos
1. Aprovação da política jurídica/comercial de suspensão, aviso prévio, prazo de tolerância e reativação.
2. Registro persistente **por parcela** dos vencimentos conferidos por API Asaas autenticada, com migracão, idempotência e auditabilidade.
3. Homologação da efetiva liquidação, reversão, estorno, chargeback e inadimplência com webhooks reais de Sandbox.
4. Ativação/suspensão transacional apenas após critérios documentados e fluxo de revisão, com proteção contra concorrência e recuperação.
5. Migrations e backups remotos devem ser revisados antes de qualquer deploy; Production Asaas permanece desligado.
