# PVH Saúde — execução da regressão Asaas integralmente em C#

Data: 12/12/2026.

## Mudança aplicada
- O runner principal está em `tests/Usuario.FormTests/AsaasRegressaoOfflineRunner.cs`.
- O projeto de testes existente `tests/Usuario.FormTests` passa a aceitar `--asaas-regressao-offline` e executa **30 suítes C#** sequencialmente, sem iniciar PowerShell ou executar `.ps1`.
- Mantém contagem de linhas `PASS:`, falha imediatamente caso uma suíte lance exceção ou não confirme resultados, e imprime o sumário final.
- Os scripts `.ps1` antigos permanecem no repositório **apenas por compatibilidade histórica**, sem fazer parte do novo runner C#. O novo runner não executa os 2 preflights mock legados em PowerShell.
- Resultado validado: **30/30 suítes, 588/588 verificações, exit code 0**, em execução inteiramente pelo processo `dotnet`. As duas suítes mock PowerShell antigas não estão incluídas nesse total.

## Comando recomendado
No diretório raiz do projeto:

```powershell
dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas-regressao-offline
```

Ou, após build:

```powershell
dotnet tests/Usuario.FormTests/bin/Release/net10.0/Usuario.FormTests.dll --asaas-regressao-offline
```

A sintaxe acima é um comando `dotnet`; não chama scripts PowerShell. O terminal PowerShell do Windows pode ser usado apenas como shell para iniciar o executável .NET.

## Cuidados
- Executar somente no ambiente de desenvolvimento, com bancos SQL LocalDB temporários.
- Os testes não utilizam chaves reais e não fazem POST remoto ao Asaas. A aplicação Production permanece desativada.
- Não substituir sem revisão as rotinas operacionais legadas `.ps1` usadas em processos administrativos ou outros serviços. Migração de cada rotina de produção para C# requer auditoria separada para manter equivalência de segurança, backup e rollback.
- Arquivos `graphify-out` não integram esta entrega.
