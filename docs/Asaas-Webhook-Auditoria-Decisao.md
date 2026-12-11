# Asaas Sandbox — Etapa 12: auditoria e decisão supervisionada

Implementada em 11/12/2026 no computador 080001325ADPLAN, com persistência no SQL Server e testes em LocalDB descartável. Não habilita pagamentos, baixas nem produção.

## Escopo implementado

- `AsaasWebhookDecisaoAuditoria`: registro persistente de ID do evento, decisão, responsável, justificativa, lease, tentativa e data UTC.
- Decisões permitidas: `EncaminharRevisao` e `Rejeitar`. `EncaminharRevisao` não confirma pagamento ou regularidade financeira; somente indica que a análise deve continuar.
- API interna `AsaasWebhookDecisaoSupervisionadaService.RegistrarAsync`, sem rota HTTP pública nem acionamento automático.
- Exige flags de inbox/queue/recuperação/inspeção e nova `Asaas:Sandbox:SupervisedDecisionEnabled=true`, desabilitada por padrão.
- O serviço valida a integridade do evento, o estado e o token de lease vigente e a tentativa registrada. Encerramento da reserva e criação da auditoria ocorrem na mesma transação.
- Índice SQL único por `EventoId` impede decisão duplicada, inclusive entre processos concorrentes. A auditoria não oferece edição nem exclusão no código; políticas de retenção, permissões SQL e backup ainda exigem governança.
- O identificador de responsável é fornecido pelo chamador; antes de conectar a uma UI/API, deve ser derivado de identidade autenticada e autorização verificadas no servidor, nunca de texto livre enviado pelo navegador.

## Arquivos principais

- `src/Domain/Entities/AsaasWebhookDecisaoAuditoria.cs`
- `src/Infra/Infra.Data/Config/AsaasWebhookDecisaoAuditoriaConfig.cs`
- `src/Api/Services/AsaasWebhookDecisaoSupervisionadaService.cs`
- Migration: `AsaasWebhookAuditoriaDecisao` (a aplicar somente após revisão e backup)
- `tests/Usuario.FormTests/AsaasWebhookDecisaoAuditoriaTests.cs`

## Testes e pendências

Testes específicos executados: 17 PASS, 0 erros e 0 avisos no build Release. Nenhuma migration aplicada no banco principal ou VPS.

Faltam: vincular responsável a autenticação/autorização efetiva; auditoria de leitura e controle de acessos; monitoramento e alertas; revisão de estados após lease vencido; homologação externa de webhook HTTPS no Sandbox; conciliação supervisionada e eventual fluxo de baixa com aprovação explícita. Production e integrações financeiras permanecem desligadas.
