# Asaas — recepcao generica de webhooks (fase 7)

## Status

Codigo implementado e testado com banco LocalDB efemero. **Nenhum evento de producao foi recebido e nenhuma migration foi aplicada na VPS.**
A ativacao nao faz parte desta fase.

## Projeto

- API: `src/Api/Services/AsaasWebhookRecepcaoGenerica.cs`
- Rota existente: `POST /api/integracoes/asaas/webhook`
- Persistencia isolada: `dbo.AsaasEventoRecepcao`
- Entidade: `src/Domain/Entities/AsaasEventoRecepcao.cs`
- Migration EF: `20261211124844_AsaasEventoRecepcaoGenerica`
- Testes: `tests/Usuario.FormTests/AsaasWebhookRecepcaoGenericaTests.cs`
- Caixa financeira legada `dbo.AsaasEventoWebhook` continua exclusiva do processamento Sandbox homologado.

## Mecanismos de protecao

1. Somente ambiente **Sandbox**, `Asaas:Enabled=true`, `Asaas:SandboxWebhooksEnabled=true` e `Asaas:Sandbox:AllEventsInboxEnabled=true`. Ultima flag nao configurada por padrao.
2. Autenticacao via header `asaas-access-token` ja validado pela inbox legada, sem aceitar credencial como token.
3. Chave obrigatoria `Asaas:Sandbox:WebhookInboxEncryptionKey` contendo 32 bytes em base64 (fornecida por secret manager, nunca no Git).
4. Ate 32768 bytes e 32 niveis de JSON; campos `id` e `event` obrigatorios; ambiente divergente rejeitado.
5. Corpo original do evento cifrado com AES-GCM e nonce aleatorio por evento; metadados do evento usados como dados adicionais autenticados. SHA-256 calculado sobre a representacao JSON canonica (ordem de campos de objetos e espacos nao afetam o fingerprint; ordem de arrays e valores distintos afetam). Propriedades JSON duplicadas, inclusive aninhadas, sao rejeitadas.
6. Chave primaria unica `EventoId` no SQL Server e a autoridade final entre processos/instancias concorrentes. Reentrega equivalente responde 200; mesmo ID com outro conteudo semantico responde 409. Erros SQL fora de duplicacao nao sao aceitos como sucesso.
7. Nenhum worker, baixa financeira, chamada de escrita Asaas ou reprocessamento foi adicionado.
8. `AsaasMigrationGate` impede migrations automaticas quando `Asaas:Environment=Production`, mesmo desabilitado.

## Verificacao local

```powershell
dotnet build tests/Usuario.FormTests -c Release
dotnet tests/Usuario.FormTests/bin/Release/net10.0/Usuario.FormTests.dll --asaas-webhook-generico
dotnet build src/Tools.Asaas -c Release
dotnet src/Tools.Asaas/bin/Release/net10.0/PVHSAUDE.Tools.Asaas.dll regressao-offline .
```

## Antes de qualquer implantacao

- Revisar migration, executar backup e planejar aplicacao manual com governanca de banco.
- Provisionar chave de criptografia com politica de backup, rotacao e restauracao.
- Homologar recebimento, reentrega, retentativas, indisponibilidade do SQL e limites com Sandbox.
- Decidir politica de retencao LGPD, mascaramento, acesso e monitoramento.
- Nao usar a inbox generica para reconciliacao financeira ate concluir as fases seguintes.
- Planejar integracao segregada de Production em outra fase; esta implementacao **nao libera Production**.

## Etapa 8: idempotencia e concorrencia
Teste com seis instancias e DbContexts independentes inserindo o mesmo ID simultaneamente resultou em um unico registro. Reenvio de mesmo JSON com ordem/espacos alterados nao criou duplicata; mesmo ID e payload alterado gerou conflito. SQL LocalDB efemero foi destruido apos o teste. Estes ensaios nao substituem testes de carga, falha e recuperacao em homologacao.

## Etapa 9: fila persistente, sem processamento financeiro

- `dbo.AsaasEventoFila` referencia por chave estrangeira `dbo.AsaasEventoRecepcao`, com `EventoId` como chave primaria imutavel. Uma entrega aceita cria o envelope cifrado e uma entrada da fila na mesma chamada `SaveChangesAsync`, que e transacional no provedor SQL Server.
- Estado inicial: `Pendente`, zero tentativas, sem reserva. Nenhum worker e iniciado automaticamente.
- Reservador interno: `AsaasWebhookFilaStore.ReservarProximoAsync`, protegido por opt-in isolado `Asaas:Sandbox:QueueReservationEnabled=true` **e** por todas as validacoes exigidas na recepcao generica Sandbox. A flag permanece desabilitada por padrao.
- `UPDATE` SQL Server atomico com `UPDLOCK, READPAST, ROWLOCK`, retornando ID, token de reserva (GUID), vencimento UTC (60 segundos) e numero da tentativa. Dois consumidores nao reservam o mesmo evento ao mesmo tempo.
- Estado `Reservado` nao retorna automaticamente para `Pendente`, nem depois do prazo; recuperacao, retry, dead-letter e conclusao ficam para a etapa 10, com verificacoes de token e auditoria.
- Nao ha consumidor financeiro, nem chamada de escrita ao Asaas, nem processador de webhook desconhecido. `Production` continua explicitamente bloqueado.
- Migration sequencial `AsaasWebhookFilaSegura` depende da migration anterior `AsaasEventoRecepcaoGenerica`. Nenhuma foi aplicada na VPS.
- Testes SQL LocalDB efemero: 3 eventos, 6 reservas simultaneas, exatamente 3 tokens unicos e nenhuma reserva duplicada; limpeza do banco ao final.

### Comandos de teste locais

```powershell
dotnet build tests/Usuario.FormTests -c Release
dotnet tests/Usuario.FormTests/bin/Release/net10.0/Usuario.FormTests.dll --asaas-fila
dotnet build src/Tools.Asaas -c Release
dotnet src/Tools.Asaas/bin/Release/net10.0/PVHSAUDE.Tools.Asaas.dll regressao-offline .
```

Antes da homologacao, revisar permissionamento SQL, expiracao do lease, politica de reprocessamento e observabilidade. Nao configurar opt-in ou aplicar migrations em producao antecipadamente.