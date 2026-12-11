# Asaas Sandbox - Etapa 11: inspecao supervisionada de webhooks

Implementado em 11/12/2026 no dispositivo 080001325ADPLAN. Esta etapa adiciona uma consulta interna somente leitura dos eventos da inbox generica, nao um worker ou processamento financeiro.

## Controles

- Exige os gates existentes de recepcao Sandbox, reserva e recuperacao, mais `Asaas:Sandbox:SupervisedInspectionEnabled=true` (ausente/desligado por padrao).
- O chamador deve possuir um lease de fila vigente, confirmado novamente no SQL por EventoId, LeaseId, estado Reservado e vencimento.
- O corpo cifrado AES-GCM e decifrado apenas em memoria com a chave de Sandbox, AAD vinculada ao evento e tipo, e os bytes de texto e chave sao limpos quando possivel.
- Depois da decifragem, o envelope e revalidado contra ID, tipo, categoria e SHA-256 canonico armazenados. Duplicatas JSON, inconsistencias e adulteracao nao sao aceitas.
- O retorno e apenas `Status`, `Classificacao`, `IntegridadeValida` e `Tentativas`; nao retorna payload, CPF, dados de pagamento nem chave.
- Eventos financeiros sao classificados `RevisaoFinanceira`; desconhecidos `RevisaoDesconhecido`; demais `RevisaoOperacional`. Todos exigem revisao antes de conciliacao.
- Nao altera `ProcessadoEmUtc`, a tabela de baixas nem o estado da fila. Um resultado `IntegridadeValidada` nao comprova pagamento nem autoriza liberar carteirinha.
- A inspecao nao e registrada em tabela de auditoria persistente nesta etapa; eventuais trilhas administrativas e aprovacao humana exigem desenho posterior.

## Verificacao

Comandos locais: `dotnet build tests/Usuario.FormTests -c Release` e `dotnet tests/Usuario.FormTests/bin/Release/net10.0/Usuario.FormTests.dll --asaas-inspecao`. Suite de inspeção: 13 PASS no LocalDB descartavel, incluindo falso lease, hash alterado e envelope corrompido. Regressao consolidada: executar `dotnet src/Tools.Asaas/bin/Release/net10.0/PVHSAUDE.Tools.Asaas.dll regressao-offline .` apos compilar Tools.Asaas e testes.

## Pendencias

- Adicionar trilha persistente de auditoria para decisões humanas com politicas de retencao e acesso.
- Adicionar operacao supervisionada para revisar, recusar ou encaminhar evento a conciliacao; nao automatizar baixa.
- Homologar HTTPS real, falhas SQL, monitoramento e alarme de falhas definitivas em ambiente Sandbox autorizado.
- Nao habilitar escrita real, baixa financeira, webhook externo, producao ou WhatsApp nesta etapa.
