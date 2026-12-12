# PVH Saúde — Fase 9 do parcelamento: fechamento auditado da fila

Data: 12/12/2026. Entrega local, sem deploy ou mudança de configuração remota.

## Implementação
- Novo serviço interno `AsaasWebhookParcelasDecisaoSupervisionada`, sem endpoint público e sem agendamento.
- Requer flags independentes `Asaas:Sandbox:InstallmentBridgeDecisionEnabled`, `InstallmentBridgeEnabled`, `SupervisedDecisionEnabled` e as flags preexistentes de inspeção, recepção criptografada, fila e recuperação. Ausência da nova flag = bloqueado.
- Usa a ponte da fase 8 para validar integridade da inbox criptografada, lease vigente e pertencimento ao ledger, encaminhando somente os metadados à inbox financeira.
- Após a validação, encerra o lease de fila, grava decisão `EncaminharRevisao` (ID do responsável, motivo e tentativa) e marca a inbox genérica como encaminhada, na mesma transação SQL.
- O UPDATE de fechamento exige lease atual não expirado, tentativa correspondente, pagamento individual presente no agrupamento Asaas e evento financeiro ainda pendente. Auditoria duplicada é impedida pelo índice único de `EventoId`. Falha na atualização da inbox cancela toda a transação.
- O serviço **não** marca `AsaasEventoWebhook.ProcessadoEmUtc`, não confirma pagamentos e não libera carteirinha. A conciliação efetiva continua sujeita a GET autenticado ao Asaas Sandbox, identificação do cliente, valor, grupo e estado financeiro.

## Validação
- Nova suíte `--asaas-webhook-parcelas-decisao-sql`: 17 verificações aprovadas em banco SQL LocalDB isolado.
- Cenários: flag desligada por padrão, lease falsificado, registro legítimo, auditoria de responsável, confirmação de transação, reentrada idempotente, parcela desconhecida, integridade da inbox e bloqueio integral em Production.
- A regressão offline passa agora por 23 suítes e 463 verificações, mais dois scripts de preflight simulados. Nenhuma chave API Asaas foi acessada e não houve cobranças ou webhooks reais.
- Não foi necessária migration nesta etapa.

## Pendências
- A fase atual oferece um serviço de operação supervisionada; ainda é necessário vincular a um fluxo administrativo aprovado com autorização de operador e rate limit, antes de considerá-lo disponível na aplicação.
- A conciliação financeira individual continua sem execução automática no worker. Definir os limites de retry, a telemetria, classificação de falhas, auditoria de exceções e processo de reenvio seguro.
- Homologar eventos reais no Sandbox, definir elegibilidade e suspensão da carteirinha após estorno/chargeback e revisar as migrations pendentes antes de qualquer implantação na VPS.
- Não habilitar o Asaas de produção antes de validação formal.

## Operação
- VPS Production mantém `Asaas__Enabled=false`, API/Web/Caddy/SQL saudáveis; HMLG mantém writes/checkout/baixa desligados.
- Nenhuma alteração em Docker Compose, banco de dados remoto, credenciais, flags financeiras ou website.
- Os arquivos `graphify-out` não integram o commit.
