# Regressão Asaas offline por plataforma — 27/12/2026

A regressão integral usa SQL Server LocalDB descartável em 28 das 39 suítes. LocalDB é exclusivo do Windows. A tentativa de executar uma suíte SQL no Linux antes desta correção terminava com PlatformNotSupportedException.

## Execução

- Windows com LocalDB: `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas-regressao-offline`
- Linux ou Windows, sem conexão SQL: `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas-regressao-offline-portatil`

O modo portátil é deliberadamente parcial. Ele usa uma lista explícita de 11 suítes, imprime cada uma das 28 não executadas e não as contabiliza como aprovadas. O modo completo ou uma suíte SQL da regressão solicitada isoladamente no Linux termina com código 2 antes da abertura de SQL. Nenhum alvo alternativo é introduzido. As proteções de reserva e exclusão de bancos descartáveis não foram alteradas.

## Evidência local

- Build Release: 0 erros e 0 avisos.
- Windows, modo portátil: 11 suítes, 292 verificações, código 0.
- Linux (contêiner ASP.NET 10.0.16 local, montagem somente leitura, sem rede): 11 suítes, 292 verificações, código 0; modo completo e suíte de reserva SQL recusados com código 2.
- Nenhuma alteração de runtime, produção, migrations operacionais, credenciais ou API Asaas real.

Esta correção não equivale à homologação SQL em Linux. A regressão SQL integral deve ser executada em LocalDB descartável no Windows. Uma futura alternativa SQL Linux exige desenho e prova de isolamento independentes, sem relaxar a trava de segurança.

- Regressao integral Windows LocalDB: 39/39 suites e 884 verificacoes, codigo 0; reserva SQL: 50 verificacoes.
