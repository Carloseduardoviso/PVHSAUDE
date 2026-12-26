using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionFluxoEnsaioTests
{
    public static async Task Run(bool schema = false)
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or JsonException or AsaasWebhookIdConflitanteException)
            { Console.WriteLine("PASS: " + label); return; }
            throw new Exception("FAIL: " + label);
        }
        var database = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        var dbId = Guid.NewGuid();
        var account = Guid.NewGuid();
        await using var fixture = new Context(options, null!);
        async Task<T> Store<T>(Func<AsaasProductionReservaEnsaioStore, Task<T>> run)
        {
            await using var ctx = new Context(options, null!);
            return await run(new AsaasProductionReservaEnsaioStore(ctx, dbId, account));
        }
        async Task<T> Queue<T>(Func<AsaasProductionFilaEnsaioStore, Task<T>> run)
        {
            await using var ctx = new Context(options, null!);
            return await run(schema ? AsaasProductionFilaEnsaioStore.CriarPersistenciaEnsaio(ctx, dbId, account) : new AsaasProductionFilaEnsaioStore(ctx, dbId, account));
        }
        async Task<bool> Receive(string id, string tipo = "PAYMENT_RECEIVED", bool enfileirar = true)
        {
            await using var ctx = new Context(options, null!);
            var body = Encoding.UTF8.GetBytes(AsaasProductionWebhookEnsaioTests.Body.Replace("evt_synthetic", id)
                .Replace("PAYMENT_RECEIVED", tipo));
            var inbox = schema ? AsaasProductionWebhookEnsaioStore.CriarPersistenciaEnsaio(ctx, dbId, account) : new AsaasProductionWebhookEnsaioStore(ctx, dbId, account);
            return enfileirar ? await inbox.ReceberEEnfileirarAsync(AsaasProductionWebhookEnsaioTests.Token, body, default)
                : await inbox.ReceberAsync(AsaasProductionWebhookEnsaioTests.Token, body, default);
        }
        string Sql(string text) => !schema ? text : text
            .Replace("dbo.AsaasProductionEventoEnsaio", "dbo.AsaasProductionEvento", StringComparison.Ordinal)
            .Replace("dbo.AsaasProductionFilaEnsaio", "dbo.AsaasProductionFila", StringComparison.Ordinal)
            .Replace("dbo.AsaasProductionDecisaoEnsaio", "dbo.AsaasProductionDecisao", StringComparison.Ordinal)
            .Replace("dbo.AsaasProductionLedgerEnsaio", "dbo.AsaasProductionLedger", StringComparison.Ordinal);
        FormattableString Fmt(FormattableString sql) =>
            System.Runtime.CompilerServices.FormattableStringFactory.Create(Sql(sql.Format), sql.GetArguments());
        IQueryable<T> RawQuery<T>(string sql) => fixture.Database.SqlQueryRaw<T>(Sql(sql));
        IQueryable<T> Query<T>(FormattableString sql) => fixture.Database.SqlQuery<T>(Fmt(sql));
        Task<int> RawExec(string sql) => fixture.Database.ExecuteSqlRawAsync(Sql(sql));
        Task<int> Exec(FormattableString sql) => fixture.Database.ExecuteSqlInterpolatedAsync(Fmt(sql));
        Task<int> LedgerCount() => RawQuery<int>(
            "SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync();
        Task<decimal> Net() => RawQuery<decimal>(
            "SELECT COALESCE(SUM(CASE WHEN Operacao='BAIXA' THEN Valor ELSE -Valor END),0) AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync();
        Task<string> State(string id) => Query<string>(
            $"SELECT Estado AS [Value] FROM dbo.AsaasProductionFilaEnsaio WHERE EventoId={id}").SingleAsync();
        Task<AsaasProductionFilaEnsaioReserva?> Reserve() => Queue(x => x.ReservarProximoAsync(default));
        Task<bool> Register(AsaasProductionEventoObservation receipt) => Queue(x => x.RegistrarDecisaoAsync(receipt, default));
        Task<bool> Finish(AsaasProductionEventoObservation receipt) => Queue(x => x.AplicarEConcluirFluxoEnsaioAsync(receipt, default));
        var plano = new Plano("Plano ficticio", null, 89.90m, Periodicidade.Mensal, null);
        var adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
            plano.Id, plano.Nome, 89.90m, 0, "", "");
        var cliente = AsaasClienteVinculo.CriarParaAmbiente("Production", null, adesao.Id);
        cliente.VincularCliente("cus_synthetic");
        var req = Guid.NewGuid();
        const string remoteAccount = """
            {"id":"account_synthetic","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}
            """;
        async Task<AsaasProductionEventoObservation> Observe(AsaasProductionFilaEnsaioReserva lease, string status)
        {
            var snapshot = await Queue(x => x.PrepararConsultaAsync(lease.EventoId, lease.LeaseId, default));
            var payment = JsonSerializer.Serialize(new { id = "pay_synthetic", externalReference = "pvh-" + req.ToString("N"),
                customer = "cus_synthetic", billingType = "PIX", value = 89.90m, deleted = false, status });
            using var handler = new AsaasProductionEventoDecisaoEnsaioTests.FakeHandler(remoteAccount, payment);
            using var http = new HttpClient(handler);
            var receipt = await new AsaasProductionConsultaClient(http,
                AsaasProductionEventoDecisaoEnsaioTests.Config(dbId, account)).ObservarEventoAsync(snapshot, default);
            if (handler.Calls != 2) throw new Exception("FAIL: GET ficticio estrito");
            return receipt;
        }
        const string evt = "evt_fluxo_confirm", failed = "evt_fluxo_rollback";
        try
        {
            await fixture.Database.MigrateAsync();
            if (!schema)
            {
                await AsaasProductionWebhookEnsaioTests.CriarTabelaRecepcaoAsync(fixture);
                await AsaasProductionFilaEnsaioTests.CriarTabelaFilaAsync(fixture);
                await AsaasProductionEventoDecisaoEnsaioTests.CriarTabelaDecisaoAsync(fixture);
                await AsaasProductionEventoDecisaoEnsaioTests.CriarTabelaLedgerAsync(fixture);
            }
            else
                Check(await RawQuery<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name LIKE 'AsaasProduction%Ensaio'").SingleAsync() == 0,
                    "Schema EF sem tabelas de fixture legadas");
            await Exec(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Production"}, {dbId}, {account})");
            fixture.AddRange(plano, adesao, cliente);
            await fixture.SaveChangesAsync();
            var reservaId = await Store(x => x.ReservarAdesaoAsync(req, adesao.Id, 89.90m,
                new DateTime(2027, 1, 15), "PIX", default));
            var ticket = (await Store(x => x.PrepararEmissaoSimuladaAsync(req, default)))!;
            var transport = new AsaasProductionEmissaoEnsaioTests.FakeTransport(p =>
                AsaasProductionEmissaoEnsaioTests.Response(p, "pay_synthetic"));
            var emitted = await new AsaasProductionEmissaoEnsaioClient(
                AsaasProductionEmissaoEnsaioTests.Config(dbId, account), transport).SimularAsync(ticket, default);
            Check(await Store(x => x.VincularEmissaoSimuladaAsync(req, emitted, default)) ==
                AsaasProductionReferenceOutcome.CorrespondenciaUnica && transport.Calls == 1 &&
                await LedgerCount() == 0, "Emissao ficticia vincula mas nao confirma ou baixa");

            await RawExec("""
                CREATE TRIGGER dbo.AsaaSFluxoFilaFalha ON dbo.AsaasProductionFilaEnsaio AFTER INSERT
                AS BEGIN SET NOCOUNT ON; THROW 51001,'Falha sintetica da fila',1; END;
                """);
            try { _ = await Receive(failed); throw new Exception("FAIL: fila deveria falhar"); }
            catch (Microsoft.Data.SqlClient.SqlException e) when (e.Number == 51001)
            { Console.WriteLine("PASS: falha de fila durante recepcao atomica"); }
            finally { await RawExec("DROP TRIGGER dbo.AsaaSFluxoFilaFalha"); }
            Check(await RawQuery<int>(
                "SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionEventoEnsaio").SingleAsync() == 0 &&
                await Reserve() is null, "Rollback recepcao/fila nao deixa evento orfao");

            if (!schema)
                Check(await Receive(evt, "PAYMENT_CONFIRMED", enfileirar: false) && await Reserve() is null,
                    "Crash simulado apos recibo duravel antes da fila");
            else
            {
                await Reject(() => Receive(evt, "PAYMENT_CONFIRMED", enfileirar: false),
                    "Schema EF bloqueia recibo isolado sem fila");
                Check(await Reserve() is null && await RawQuery<int>("SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionEventoEnsaio").SingleAsync() == 0,
                    "Recibo isolado bloqueado sem gravacao");
            }
            Check(await Receive(evt, "PAYMENT_CONFIRMED") && !await Receive(evt, "PAYMENT_CONFIRMED"), "Reentrega recupera fila e idempotencia");
            var lease = (await Reserve())!;
            Check(lease.EventoId == evt && await State(evt) == "Reservado", "Fila E2E reserva evento recuperado");
            await Reject(() => Queue(x => x.ConcluirAsync(evt, lease.LeaseId, default)),
                "Conclusao generica bloqueada no fluxo financeiro");
            await Reject(() => Queue(x => x.EnfileirarAsync(evt, default)), "Fila financeira nao aceita modo generico");
            if (schema)
            {
                await Reject(() => Receive("evt_fluxo_CONFIRM", "PAYMENT_CONFIRMED"),
                    "Alias case de evento persistente bloqueado");
                await using var wrong = new Context(options, null!);
                await Reject(() => AsaasProductionFilaEnsaioStore.CriarPersistenciaEnsaio(wrong, dbId, Guid.NewGuid()).ReservarProximoAsync(default),
                    "Marcador de conta divergente bloqueia schema");
            }
            var receipt = await Observe(lease, "CONFIRMED");
            if (schema)
            {
                await using var legacy = new Context(options, null!);
                await Reject(() => new AsaasProductionFilaEnsaioStore(legacy, dbId, account).RegistrarDecisaoAsync(receipt, default),
                    "Recibo schema nao pode registrar decisao no binding legado");
            }
            await Reject(() => Finish(receipt), "Conclusao sem decisao persistida bloqueada");
            Check(await Register(receipt), "Decisao GET persistida antes da baixa");
            await Reject(() => Queue(x => x.AplicarLedgerEnsaioAsync(receipt, default)),
                "Ledger generico bloqueado no fluxo atomico");

            await RawExec("""
                CREATE TRIGGER dbo.AsaaSFluxoConclusaoFalha ON dbo.AsaasProductionFilaEnsaio AFTER UPDATE
                AS BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM inserted WHERE Estado='Concluido' AND ExigeLedger=1)
                    THROW 51002,'Falha sintetica na conclusao',1; END;
                """);
            try { _ = await Finish(receipt); throw new Exception("FAIL: conclusao deveria falhar"); }
            catch (Microsoft.Data.SqlClient.SqlException e) when (e.Number == 51002)
            { Console.WriteLine("PASS: falha de conclusao apos INSERT do ledger"); }
            finally { await RawExec("DROP TRIGGER dbo.AsaaSFluxoConclusaoFalha"); }
            Check(await LedgerCount() == 0 && await State(evt) == "Reservado", "Rollback atomico ledger e conclusao");

            await Exec(
                $"UPDATE dbo.AsaasProductionFilaEnsaio SET LeaseAteUtc=DATEADD(SECOND,-5,SYSUTCDATETIME()) WHERE EventoId={evt}");
            await Reject(() => Finish(receipt), "Lease expirado bloqueia conclusao");
            Check(await Queue(x => x.RecuperarExpiradoAsync(evt, default)), "Recuperacao explicita apos crash");
            var retry = (await Reserve())!;
            Check(retry.LeaseId != lease.LeaseId && retry.Tentativas == 2, "Novo lease exige nova consulta");
            await Reject(() => Finish(receipt), "Recibo de lease antigo nao conclui lease novo");
            var originalTime = (await fixture.AsaasCobrancas.AsNoTracking().SingleAsync()).AtualizadoEmUtc;
            await Exec(
                $"UPDATE dbo.AsaasCobrancaVinculo SET AtualizadoEmUtc=DATEADD(SECOND,1,AtualizadoEmUtc) WHERE Id={reservaId}");
            var drift = await Observe(retry, "CONFIRMED");
            await Reject(() => Finish(drift), "Recuperacao bloqueia snapshot local alterado");
            await Exec(
                $"UPDATE dbo.AsaasCobrancaVinculo SET AtualizadoEmUtc={originalTime} WHERE Id={reservaId}");
            var changedStatus = await Observe(retry, "RECEIVED");
            await Reject(() => Finish(changedStatus), "Status novo compativel nao substitui decisao anterior");
            var renewed = await Observe(retry, "CONFIRMED");
            await Reject(() => Register(renewed), "Decisao anterior nao e substituida");
            Check(await Finish(renewed) && await LedgerCount() == 1 && await Net() == 89.90m &&
                await State(evt) == "Concluido", "Novo GET revalida decisao e conclui atomicamente");
            Check(await Query<Guid>(
                $"SELECT LeaseDecisaoId AS [Value] FROM dbo.AsaasProductionFilaEnsaio WHERE EventoId={evt}").SingleAsync() == lease.LeaseId &&
                await Query<Guid>(
                    $"SELECT LeaseConclusaoId AS [Value] FROM dbo.AsaasProductionFilaEnsaio WHERE EventoId={evt}").SingleAsync() == retry.LeaseId &&
                await RawQuery<Guid>(
                    "SELECT LeaseAplicacaoId AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync() == retry.LeaseId &&
                await RawQuery<Guid>(
                    "SELECT LeaseId AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync() == lease.LeaseId,
                "Evidencia preserva lease da decisao e da aplicacao");
            await Reject(() => Finish(renewed), "Conclusao anterior nao reutiliza lease");
            Check(!await Receive(evt, "PAYMENT_CONFIRMED") && await LedgerCount() == 1, "Reentrega terminal nao reabre");

            var concurrent = await Task.WhenAll(Receive(failed), Receive(failed));
            Check(concurrent.Count(x => x) == 1, "Reentrega concorrente apos rollback cria uma fila");
            var duplicateLease = (await Reserve())!;
            var duplicate = await Observe(duplicateLease, "RECEIVED");
            Check(await Register(duplicate) && await Finish(duplicate) && await State(failed) == "Concluido" &&
                await LedgerCount() == 1, "Outro evento mesmo pagamento conclui sem duplicar baixa");
            await Reject(() => Receive("evt_parcial", "PAYMENT_PARTIALLY_REFUNDED"), "Estorno parcial nao integral");
            const string progress = "evt_fluxo_pendente", refund = "evt_fluxo_estorno";
            Check(await Receive(progress, "PAYMENT_REFUND_IN_PROGRESS"), "Estorno pendente recebido duravelmente");
            var progressLease = (await Reserve())!;
            var pending = await Observe(progressLease, "REFUND_REQUESTED");
            Check(await Register(pending) && !await Finish(pending) && await State(progress) == "Reservado" &&
                await Net() == 89.90m, "Estorno pendente nao conclui nem altera saldo");
            Check(await Receive(refund, "PAYMENT_REFUNDED"), "Estorno integral recebido duravelmente");
            var refundLease = (await Reserve())!;
            var refunded = await Observe(refundLease, "REFUNDED");
            Check(await Register(refunded) && await Finish(refunded) && await State(refund) == "Concluido" &&
                await LedgerCount() == 2 && await Net() == 0m, "Estorno integral conclui e preserva historico");
            Check(!await fixture.AsaasBaixas.AnyAsync() && !await fixture.Pagamentos.AnyAsync() &&
                (await fixture.IntencoesVenda.AsNoTracking().SingleAsync()).Status == StatusIntencaoVenda.AguardandoPagamento &&
                (await fixture.AsaasCobrancas.AsNoTracking().SingleAsync()).CobrancaAsaasId == "pay_synthetic",
                "Fluxo completo sintetico sem baixa, pagamento ou alteracao de adesao real");
            if (schema)
            {
                Check(await fixture.AsaasProductionEventos.CountAsync(x => x.DatabaseIdentity == dbId && x.ContaAsaasIdentidade == account) == 4 &&
                    await fixture.AsaasProductionFilas.CountAsync(x => x.DatabaseIdentity == dbId && x.ContaAsaasIdentidade == account) == 4 &&
                    await fixture.AsaasProductionDecisoes.CountAsync(x => x.DatabaseIdentity == dbId && x.ContaAsaasIdentidade == account) == 4 &&
                    await fixture.AsaasProductionLedgers.CountAsync(x => x.DatabaseIdentity == dbId && x.ContaAsaasIdentidade == account) == 2,
                    "Identidade composta persistida nos quatro estagios EF");
                var otherAccount = Guid.NewGuid();
                await Exec($"INSERT INTO dbo.AsaasProductionEvento (EventoId, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade, Tipo, CobrancaId, PayloadHash, RecebidoEmUtc) VALUES ({"evt_drift"}, {"Production"}, {dbId}, {otherAccount}, {"PAYMENT_RECEIVED"}, {"pay_synthetic"}, {new string('A',64)}, SYSUTCDATETIME())");
                await Reject(() => Receive("evt_drift_novo"), "Identidade estrangeira bloqueia recepcao de outro evento");
                await Reject(() => Reserve(), "Identidade estrangeira bloqueia reserva");
                Check(await fixture.AsaasProductionEventos.CountAsync() == 5, "Drift bloqueado sem gravacao");
            }
        }
        finally { await fixture.Database.EnsureDeletedAsync(); }
    }
}