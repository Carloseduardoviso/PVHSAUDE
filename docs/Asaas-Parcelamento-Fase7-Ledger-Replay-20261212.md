# PVH Saúde — fase 7: sincronização de parcelas e reprocessamento supervisionado

Data: 12/12/2026. **Somente alterações de código e testes locais**. Não implantar nem ativar as cobranças sem homologação financeira.

## Integração do agrupamento com ledger individual

- `AsaasSandboxOperacoesClient.ConferirParcelamentoAsync` continua consultando a lista oficial autenticada do grupo em `GET /v3/installments/{id}/payments`, mas agora devolve uma coleção imutável de `AsaasParcelaVerificada` com ID da cobrança, número e valor de cada parcela.
- Antes de devolver, exige mesmo grupo, pagador, modalidade `CREDIT_CARD`, referência externa, quantidade, numeração sequencial de 1 a N, ID único por cobrança, primeiro pagamento correspondente à parcela 1, valor positivo de duas casas e soma total igual ao valor do pedido.
- `AsaasParcelamentoOrquestrador` recebe `AsaasParcelasControleService` obrigatório. Após confirmar o ID do grupo e do primeiro pagamento no SQL, grava **todas as parcelas** em transação idempotente. A etapa de gravação não usa dados do navegador.
- Na reentrada de um grupo já vinculado, repete o GET autenticado, confirma identidades e dados e consegue repor o ledger quando houve falha entre vincular o grupo e registrar as parcelas. **Não repete POST**, mesmo após timeout.
- O fluxo do pagamento avulso continua recusando uma reserva parcelada. O registro das parcelas não cria baixa nem libera carteirinha.

## Reprocessamento supervisionado de eventos fora de ordem

- `AsaasParcelasPendenciasService.ReprocessarAsync` foi criado **sem endpoint, agendamento, job ou worker**. Só atua quando invocado explicitamente por código autorizado com `Asaas:Parcelamento:ReprocessamentoSandboxEnabled=true` e todas as demais flags de webhook/leitura Sandbox e chave Sandbox verificadas.
- Consulta no SQL somente os eventos ainda não processados dos pagamentos individuais pertencentes ao grupo validado. Exige ledger completo, número e somatório coerentes com a reserva.
- Ordena por chegada e ID, e limita a **25 eventos por execução**, informando quantos foram processados, quantos permaneceram pendentes e se existem mais eventos. Eventos não suportados permanecem pendentes sem consultar API ou alterar finanças.
- Para cada evento suportado, reusa o reconciliador autenticado `AsaasParcelasConciliador`: confirma a parcela individual por GET e o status atual antes de gravar o evento e atualizar o estado da parcela na mesma transação SQL.
- Um evento recebido antes de o Asaas marcar `RECEIVED` fica pendente; em nova execução supervisionada pode ser concluído sem duplicar saldo. Não se executa POST por essa rotina.

## Testes e evidências

- `--asaas-parcelamento-emissao-sql`: 22 verificações, incluindo 3 parcelas gravadas, falha artificial do ledger, recuperação exclusivamente por GET e reexecução sem duplicar registros ou POST.
- `--asaas-parcelas-conciliacao-sql`: 30 verificações, incluindo evento fora de ordem, replay desabilitado por padrão, reprocessamento após status remoto confirmado, idempotência, evento não financeiro ignorado, ledger incompleto bloqueado, estornos, chargebacks e ausência de baixa da adesão.
- Todos os cenários usam SQL Server LocalDB descartável e API Asaas simulada. A suíte de regressão geral já inclui ambos os conjuntos.
- Sem alteração de migration, da estrutura financeira real, dos containers, das flags remotas ou das credenciais.

## Ainda não finalizado

1. Ligar o fluxo de eventos persistidos em `AsaasEventoFila` (inbox genérica) ao ledger individual de forma autenticada e auditável. Nesta entrega foi usada a estrutura de `AsaasEventoWebhook` existente.
2. Implementar worker **Sandbox** com feature flag dedicada, controle de concorrência, lote, limites, retries e métricas somente após aprovação. A rotina atual é estritamente supervisionada.
3. Definir política comercial e jurídica para liberação de carteirinhas (quitação integral, pagamento confirmado versus recebido, estorno, chargeback e cancelamento).
4. Testar cartões de crédito parcelados e webhooks efetivos no Sandbox, com os eventos de chargeback habilitados na assinatura e auditoria do Asaas.
5. Validar migrations e backup/restauração da VPS antes de qualquer deploy em homologação; ambiente Production permanece `Asaas__Enabled=false`.
6. Considerar cenários de eventos obsoletos após mudança de estado remoto e política para eventos que permanecem pendentes (sem reprocessamento ilimitado/automático).

Referência oficial: https://docs.asaas.com/reference/listar-cobran%C3%A7as-de-um-parcelamento

## Segurança operacional

Não há deploy Hostinger, criação de pagamentos reais, alteração de SQL remoto ou ativação do Asaas. As alterações preexistentes em `graphify-out/` não devem ser incluídas no commit.
