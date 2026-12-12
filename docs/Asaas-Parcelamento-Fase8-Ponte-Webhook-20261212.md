# PVH Saúde — Asaas fase 8: ponte supervisionada da fila de webhooks para parcelas

Data: 12/12/2026. Implementação e validação apenas em SQL LocalDB e mocks. Sem ativação nem implantação na Hostinger.

## Entregue

- `AsaasWebhookParcelasPonteSupervisionada`: serviço interno que encaminha metadados de um evento de pagamento da inbox genérica criptografada para a inbox financeira (`AsaasEventoWebhook`), **sem executar nenhuma conciliação financeira, baixa da adesão, liberação de carteirinha, POST Asaas ou fechamento do lease**.
- Exige `Asaas:Sandbox:InstallmentBridgeEnabled=true` (false por padrão), além das flags Sandbox de recepção, reserva, recuperação e inspeção supervisionada. Não há endpoint público, worker ou cron agendado que o chame.
- Confirma lease válido de até três tentativas, ainda dentro do prazo; valida integridade na inspeção e repete descriptografia AES-256-GCM e SHA-256 do envelope usando AAD do ID/tipo e classificação `Payment`.
- Extrai **somente** ID do evento, tipo e ID da cobrança do JSON autenticado; jamais copia o payload completo, nome, CPF, cartão, senha ou outras informações pessoais para a tabela financeira.
- Somente eventos de tipos suportados e de pagamentos já presentes no ledger com agrupamento válido podem ser encaminhados.
- Deduplicação por `EventoId`, com verificação de que o tipo e o pagamento não mudaram. Evento repetido volta `JaEncaminhado` sem nova gravação; ID conflitante retorna `ConflitoEvento`, sem sobrescrever histórico.
- Não altera `AsaasEventoFila`, não marca `AsaasEventoRecepcao.ProcessadoEmUtc` nem `AsaasEventoWebhook.ProcessadoEmUtc`. A conciliação financeira individual continua exigindo GET autenticado à API Asaas e avaliação independente de status.

## Testes e evidências

- Nova suíte `--asaas-webhook-parcelas-ponte-sql` registrada em `Program.cs` e na regressão offline.
- SQL LocalDB temporário: envelope cifrado + fila, flags desligadas/ligadas, lease falsificado, parcela legítima, repetição idempotente, pagamento desconhecido, evento não financeiro, hash adulterado, ID conflitante e proteção contra baixa automática.
- Não foram usadas chaves Asaas reais, não houve HTTP de pagamento e todos os bancos locais temporários são excluídos ao final da suíte.

## Limites e próximos passos

1. O serviço interno depende de uma **chamada supervisionada** e não é consumido por um worker. Integração automática à fila só depois de auditoria e aprovação de política de retries/backoff e limitação da taxa.
2. O encaminhamento para a inbox financeira **não é confirmação de pagamento**: a etapa financeira exige conciliação autenticada por GET, verificação do pagador/valor/grupo e checagens de estado no SQL.
3. Avaliar fechamento de lease/auditoria no mesmo procedimento transacional, para não marcar fila como concluída antes de registrar a decisão de revisão e a conciliação correta.
4. Homologar com webhooks efetivos do Asaas Sandbox, incluindo eventos fora de ordem, estornos, chargebacks e reversões.
5. Definir elegibilidade e reversão de carteirinha com o setor responsável. Não liberar por recebimento de uma parcela isolada.
6. Realizar avaliação e backup das migrations ainda pendentes antes do deploy de homologação. Não alterar o banco ou o serviço Production.

## Segurança

O Asaas real permanece desligado na VPS. A feature flag nova não foi configurada na VPS; sua ausência equivale a `false`. Os arquivos preexistentes `graphify-out` não pertencem a esta entrega.
