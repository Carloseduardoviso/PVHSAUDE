# Asaas Sandbox — Etapa 10: recuperacao segura da fila

Implementado em 11/12/2026 no dispositivo 080001325ADPLAN. Esta etapa nao ativa o consumidor financeiro, nao confirma pagamento e nao configura integracao de producao.

## Comportamento

- A recepcao e a reserva existentes continuam isoladas no Sandbox.
- Conclusao da reserva, registro de falha e recuperacao de leases vencidos dependem de `Asaas:Sandbox:QueueRecoveryEnabled=true`, alem dos gates atuais de reserva e inbox. O novo gate fica desligado quando ausente.
- O lease tem validade de 60 segundos. Conclusao e falha exigem o ID e token exatos, e nao aceitam um lease vencido ou previamente finalizado.
- Cada reserva incrementa `Tentativas`; limite de 3 reservas. Falhas com tentativas restantes voltam a `Pendente`; terceira falha ou vencimento final vai para `FalhaDefinitiva`.
- Recuperacao atomica por `UPDLOCK, READPAST, ROWLOCK` seleciona apenas um lease vencido por chamada. Nenhum agendador ou worker de recuperacao foi ativado.
- `Concluido` significa apenas que a reserva da fila foi encerrada pelo chamador; NAO significa baixa financeira ou confirmacao de pagamento. Nao ha processamento de payload nesse servico.
- Eventos em `FalhaDefinitiva` exigem investigacao humana; nao existe reenvio automatico desses eventos.

## Persistencia e testes

Migration criada: `20261211140831_AsaasWebhookFilaRecuperacao`, altera constraints de estado e lease, sem aplicacao no banco principal ou VPS.

Verificacoes: build Release com 0 erros e 0 avisos; suite `--asaas-fila` com 39 PASS em SQL LocalDB descartavel; regressao `PVHSAUDE.Tools.Asaas regressao-offline .` com 29/29 suites PASS. Nao houve chamada externa Asaas ou habilitacao financeira.

## Pendencias antes de homologar

1. Revisar e aprovar migration, backup e procedimento de implantacao isolada.
2. Definir processamento de mensagens cifradas com tratamento e classificacao de falhas, auditoria, retencao LGPD e metricas.
3. Realizar testes de indisponibilidade SQL e carga; avaliar backoff e monitoramento de dead-letter.
4. Homologar HTTPS real, entrega/reentrega e conciliacao no Asaas Sandbox autorizado.
5. Manter operacoes reais, baixa automatica, producao e WhatsApp desabilitados ate aprovacao.
