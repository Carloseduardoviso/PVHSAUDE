# Asaas Sandbox - Etapa 13: API administrativa de revisao de webhooks

Implementado em 11/12/2026 no computador 080001325ADPLAN. Esta fase cria rotas de uso administrativo interno, sem habilitacao operacional e sem efeito financeiro.

## Segurança e limites

- Controller `AsaasWebhookAdminController`, sob `api/integracoes/asaas/admin/webhooks`.
- Exige JWT autenticado com papel `Administrador`, permissao de menu `Financeiro` e autorizacao financeira `Configurar`.
- O responsável pela decisão e o GUID extraído do claim autenticado `NameIdentifier`, jamais um campo enviado pelo cliente.
- Rotas indisponíveis ate a flag `Asaas:Sandbox:AdminWebhookReviewEnabled=true` e todos os gates existentes de Inbox, reserva, recuperacao, inspecao e decisao estarem efetivos; fora do Sandbox, resposta 503.
- Sem cache de resposta; operações POST com rate limit da politica `login` existente.
- `POST /reservar` devolve lease apenas a administrador autorizado. O token de lease e confidencial e nao deve ser registrado em logs, compartilhado ou exposto em interfaces nao autorizadas.
- `POST /inspecionar` verifica lease e integridade do payload sem retornar corpo do evento, chave ou dados pessoais.
- `POST /decidir` aceita apenas `EncaminharRevisao` ou `Rejeitar` e justificativa validada; revalida lease/integriade e grava auditoria com encerramento da reserva numa transacao SQL.
- `GET /auditoria/{eventoId}` permite consultar resultado da decisao registrada sem o payload cifrado.
- Nao existe rota para confirmar pagamento, liberar carteirinha, conciliar automaticamente ou habilitar cobranca de producao.

## Verificacoes

Suite `--asaas-webhook-admin`: 18 PASS em LocalDB descartavel, build Release com 0 erros e avisos. Cobertura de administrador, operador comum, menu ausente, identidade invalida, gate desabilitado, lease adulterado, dados sigilosos, decisao, duplicidade e Production.

## Pendencias

- Realizar teste real HTTP/JWT completo em ambiente de homologacao e integrar UX administrativa restrita.
- Planejar protecao de tokens de lease no frontend; idealmente centralizar reserva/inspecao/decisao sem revelar lease ao navegador.
- Revisar migracoes pendentes, backup do banco de homologacao e trilhas de auditoria, sem executar migrations da VPS/producao nesta etapa.
- Homologar ciclo HTTPS no Asaas Sandbox, monitoramento, divergencias e conciliacao supervisionada antes de liberar automacoes financeiras.
- Operações externas, webhooks reais e baixa financeira continuam desligadas por padrao.
