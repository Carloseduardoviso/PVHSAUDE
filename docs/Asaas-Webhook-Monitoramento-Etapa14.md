# Etapa 14 — Monitoramento de webhooks Asaas Sandbox

Implementada em 11/12/2026 no computador 080001325ADPLAN. Painel de metadados **somente leitura**. Não emite cobranças, não interpreta pagamento como confirmado e não libera carteirinha.

## API e painel

- `AsaasWebhookMonitoramentoService`: contagens SQL por estado da fila (pendentes, reservados, concluídos, falhas definitivas), reservas vencidas e decisões auditadas.
- `GET /api/integracoes/asaas/admin/webhooks/monitoramento?estado=...&pagina=...` retorna no máximo 20 eventos por página. Os filtros admitidos são Pendente, Reservado, Concluido, FalhaDefinitiva, ou todos.
- Exige JWT válido, papel Administrador, menu Financeiro e operação financeira Configurar; sem perfil/menu retorna 403.
- Gate específico `Asaas:Sandbox:WebhookMonitoringEnabled=true`, além de `Asaas:Sandbox:AdminWebhookReviewEnabled=true` e requisitos da inbox. Desligado por padrão, sem configuração habilitante no repositório.
- Retorno de metadados: ID do evento, tipo, categoria, estado, tentativas, datas e decisão. Não inclui corpo criptografado, chave, PII, CPF ou token de reserva.
- Painel ASP.NET MVC `/Administracao/AsaasWebhooks`: cards, tabela, filtros e paginação, integração com JWT administrativo existente. Link no menu apenas para Administrador com operação Configurar do Financeiro.
- A tela não dispõe de botões para reservar, decidir, conciliar, baixar ou criar cobrança; eventos com falhas definitivas requerem intervenção operacional.
- Caches de resposta desabilitados. Nenhum job/agendador alterado.

## Verificação

- Compilação Release de `src/Web` e `tests/Usuario.FormTests` aprovada, zero erros e zero avisos.
- `--asaas-webhook-monitoramento`: 20 verificações aprovadas no LocalDB descartável. Regressão Asaas integrada incluída.
- O estado do Sandbox pode variar por máquina, variáveis de ambiente e segredos; não confundir validação local com disponibilidade da instância Hostinger.

## Pendências antes da produção

- Validar HTTP/JWT real entre Web e API no ambiente de homologação e revisão do layout no navegador.
- Aprovar e aplicar migrations de 10–12 em SQL de **homologação isolado**, somente após backup.
- Revisar segurança, retention/LGPD, métricas, limites de taxa, alertas e procedimento de incidentes.
- Concluir homologação externa de cobrança de teste, PIX/boleto/cartão, HTTPS webhook e confirmação idempotente.
- Não alterar flags de pagamentos/financeiro/worker/produção sem aprovação explícita.
