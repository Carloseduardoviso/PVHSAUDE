# PVH Saúde — fase 6: conciliação autenticada por parcela

Data: 12/12/2026. Escopo restrito ao código e testes **locais**, sem deploy na Hostinger nem cobranças novas.

## Implementação

1. `AsaasSandboxOperacoesClient.ConsultarParcelaAsync`: consulta exclusivamente por GET a API Sandbox `/v3/payments/{id}`, validando ID, agrupamento, número da parcela, valor positivo com duas casas, cliente, meio, referência externa e status remoto.
2. `AsaasParcelasConciliador.ConciliarAsync`: novo serviço supervisionado, sem rota pública nem worker automático. Requer flags Sandbox, evento previamente recebido na inbox, parcela cadastrada no ledger, reserva ativa de crédito parcelado e vinculação válida do cliente Asaas à adesão.
3. A resposta GET é comparada ao registro imutável no SQL: pagamento, grupo, número, valor da parcela, cliente Asaas, meio e referência externa. O tipo de evento também deve ser compatível com o **status atual** do Asaas.
4. Com as conferências aprovadas, bloqueio SQL `sp_getapplock` por agrupamento; alteração do estado da parcela e marcação do evento como processado na **mesma transação**. Caso remoto/SQL diverjam, o evento permanece pendente.
5. Eventos distintos mas financeiramente equivalentes (por exemplo `PAYMENT_CONFIRMED` e `PAYMENT_RECEIVED`) são consumidos sem substituir o comprovante original e sem duplicar saldo, após nova validação na API. Reentrega do mesmo evento não provoca nova chamada GET.
6. Estorno exige `REFUNDED` remoto. Chargeback exige status remoto de disputa. Eventos fora de ordem não são convertidos automaticamente em quitação.
7. **A adesão não é baixada, o contrato não é criado e a carteirinha não é liberada.** O ledger continua isolado da rotina financeira avulsa.

## Testes

- Nova suíte `--asaas-parcelas-conciliacao-sql`, usando SQL LocalDB temporário e mock HTTP com somente GET.
- Cenários: cobrança pendente, cliente divergente, valor divergente, agrupamento e número divergentes, referência inválida, recebimento válido, reentrega idempotente, confirmação secundária sem duplicação, estorno antes/depois da confirmação remota, chargeback validado, flag desligada e ausência de baixa da adesão.
- Suíte incorporada a `scripts/Testar-Regressao-Asaas-Offline.ps1`.
- Nenhuma chave real consultada nem cobrança externa realizada pelos testes.

## Pendências antes de ativar o processamento automático

- Integrar o registro de todas as parcelas remotas (`RegistrarGrupoConferidoAsync`) à orquestração, com dados obtidos de consulta autenticada do agrupamento; nunca aceitar uma lista originada do navegador.
- Integrar o novo reconciliador ao fluxo de webhook/worker **somente no Sandbox** com feature flag independente e retry controlado, preservando a reconciliação avulsa para PIX, boleto e cartão à vista.
- Validar configuração e recebimento dos eventos de chargeback na conta Asaas Sandbox; o webhook atualmente configurado pode não assinar esses eventos.
- Homologar estornos parciais, recuperação de chargeback, eventos atrasados e a diferença entre pagamento confirmado e valores efetivamente creditados. Não interpretar `PAYMENT_CONFIRMED` como liquidação bancária automática.
- Aprovar política formal de liberação de carteirinha e elegibilidade, independentemente do status de uma parcela, e implementar testes de reversão.
- Revisar migrações pendentes, backups e esquema real da VPS antes de qualquer alteração de homologação; não atualizar produção sem autorização específica.

Referências: https://docs.asaas.com/docs/webhook-para-cobrancas e https://docs.asaas.com/reference/listar-cobran%C3%A7as-de-um-parcelamento

## Segurança

Production mantém Asaas financeiro desligado; esta etapa não aplica migration, não liga flags e não modifica containers. Os artefatos preexistentes de Graphify são preservados.
