using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionEventoDecisaoEnsaioTests
{
    private const string Key = "$aact_prod_fake_not_a_secret";
    private const string RemoteAccount = """
        {"id":"account_synthetic","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}
        """;
    internal sealed class FakeHandler(string account, string payment) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var path = ++Calls == 1 ? "myAccount/status/" : "payments/pay_synthetic";
            if (Calls > 2 || request.RequestUri?.AbsoluteUri != "https://api.asaas.com/v3/" + path ||
                request.Method != HttpMethod.Get || request.Content is not null ||
                !request.Headers.TryGetValues("access_token", out var tokens) || tokens.Single() != Key)
                throw new Exception("FAIL: GET ficticio estrito");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Calls == 1 ? account : payment, Encoding.UTF8, "application/json")
            });
        }
    }

    internal static IConfiguration Config(Guid db, Guid account)
    {
        var values = new Dictionary<string, string?>
        {
            ["Asaas:Environment"] = "Production", ["Asaas:Enabled"] = "false",
            ["Asaas:Production:ReadOnlyProbeEnabled"] = "true", ["Asaas:Production:ApiKey"] = Key,
            ["Asaas:Production:RemoteAccountId"] = "account_synthetic",
            ["Asaas:DatabaseIdentity"] = db.ToString(), ["Asaas:Production:AccountIdentity"] = account.ToString()
        };
        foreach (var flag in new[] { "SandboxWritesEnabled", "SandboxCheckoutEnabled",
            "SandboxPublicCheckoutEnabled", "SandboxMensalidadeCheckoutEnabled",
            "SandboxSegundaViaBeneficiarioEnabled", "SandboxWebhooksEnabled",
            "SandboxFinancialPostingEnabled", "SandboxWorkerEnabled", "SandboxReadProbeEnabled" })
            values["Asaas:" + flag] = "false";
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    internal static Task CriarTabelaDecisaoAsync(Context fixture) =>
        fixture.Database.ExecuteSqlRawAsync("""
                CREATE TABLE dbo.AsaasProductionDecisaoEnsaio (
                    EventoId nvarchar(150) COLLATE Latin1_General_100_CI_AS NOT NULL PRIMARY KEY
                        REFERENCES dbo.AsaasProductionFilaEnsaio(EventoId),
                    LeaseId uniqueidentifier NOT NULL,
                    Tipo nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    CobrancaId nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    PayloadHash char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    StatusRemoto nvarchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    SnapshotHash char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    ContextHash char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    Tentativa int NOT NULL CHECK (Tentativa BETWEEN 1 AND 3),
                    RegistradoEmUtc datetime2 NOT NULL
                );
                """);
    // Ledger append-only apenas da fixture; nao usa entidades financeiras operacionais.
    internal static Task CriarTabelaLedgerAsync(Context fixture) =>
        fixture.Database.ExecuteSqlRawAsync("""
                    CREATE TABLE dbo.AsaasProductionLedgerEnsaio (
                        EventoId nvarchar(150) COLLATE Latin1_General_100_CI_AS NOT NULL PRIMARY KEY
                            REFERENCES dbo.AsaasProductionDecisaoEnsaio(EventoId),
                        LeaseId uniqueidentifier NOT NULL,
                        LeaseAplicacaoId uniqueidentifier NOT NULL,
                        CobrancaId nvarchar(100) COLLATE Latin1_General_100_CI_AS NOT NULL,
                        ReservaId uniqueidentifier NOT NULL,
                        SolicitacaoId uniqueidentifier NOT NULL,
                        ClienteVinculoId uniqueidentifier NOT NULL,
                        ClienteAsaasId nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
                        OrigemTipo nvarchar(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
                        OrigemId uniqueidentifier NOT NULL,
                        TitularId uniqueidentifier NULL,
                        Operacao nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (Operacao IN ('BAIXA','ESTORNO')),
                        Valor decimal(18,2) NOT NULL CHECK (Valor>0),
                        Meio nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (Meio IN ('PIX','BOLETO','CREDIT_CARD')),
                        PayloadHash char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
                        SnapshotHash char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
                        RegistradoEmUtc datetime2 NOT NULL,
                        UNIQUE (CobrancaId, Operacao)
                    );
                    """);

    public static async Task Run(bool ledger = false)
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or JsonException)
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
        async Task<T> Use<T>(Func<AsaasProductionFilaEnsaioStore, Task<T>> run, Guid? conta = null)
        {
            await using var ctx = new Context(options, null!);
            return await run(new AsaasProductionFilaEnsaioStore(ctx, dbId, conta ?? account));
        }
        async Task<AsaasProductionFilaEnsaioReserva> ReceiveAndReserve(string id, string tipo, string pagamento = "pay_synthetic")
        {
            await using var ctx = new Context(options, null!);
            var body = AsaasProductionWebhookEnsaioTests.Body.Replace("evt_synthetic", id)
                .Replace("PAYMENT_RECEIVED", tipo).Replace("pay_synthetic", pagamento);
            if (!await new AsaasProductionWebhookEnsaioStore(ctx, dbId, account).ReceberAsync(
                AsaasProductionWebhookEnsaioTests.Token, Encoding.UTF8.GetBytes(body), default) ||
                !await Use(x => x.EnfileirarAsync(id, default)))
                throw new Exception("FAIL: fixture recibo/fila");
            return await Use(x => x.ReservarProximoAsync(default)) ?? throw new Exception("FAIL: fixture lease");
        }
        Task<AsaasProductionFilaConsulta> Prepare(string id, Guid lease) =>
            Use(x => x.PrepararConsultaAsync(id, lease, default));
        Task<bool> Register(AsaasProductionEventoObservation receipt) =>
            Use(x => x.RegistrarDecisaoAsync(receipt, default));
        Task<int> Count() => fixture.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionDecisaoEnsaio").SingleAsync();
        var plano = new Plano("Plano ficticio", null, 89.90m, Periodicidade.Mensal, null);
        var adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
            plano.Id, plano.Nome, 89.90m, 0, "", "");
        var cliente = AsaasClienteVinculo.CriarParaAmbiente("Production", null, adesao.Id);
        cliente.VincularCliente("cus_synthetic");
        var reserva = AsaasCobrancaVinculo.CriarParaAmbiente("Production", Guid.NewGuid(), null, adesao.Id,
            89.90m, new DateTime(2027, 1, 15), "PIX");
        reserva.VincularCobranca("pay_synthetic");
        string Payment(string status = "RECEIVED", string? reference = null, string customer = "cus_synthetic",
            decimal value = 89.90m, string billing = "PIX", bool deleted = false, string id = "pay_synthetic") =>
            JsonSerializer.Serialize(new { id, externalReference = reference ?? reserva.ReferenciaExterna,
                customer, billingType = billing, value, deleted, status });
        async Task<AsaasProductionEventoObservation?> Observe(AsaasProductionFilaConsulta snapshot, string payment,
            bool expected, int calls, string? remote = null, Guid? identity = null)
        {
            using var handler = new FakeHandler(remote ?? RemoteAccount, payment);
            using var http = new HttpClient(handler);
            AsaasProductionEventoObservation? result = null;
            try
            {
                result = await new AsaasProductionConsultaClient(http, Config(dbId, identity ?? account))
                    .ObservarEventoAsync(snapshot, default);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or JsonException)
            { }
            if ((result is not null) != expected || handler.Calls != calls)
                throw new Exception("FAIL: resultado GET ou total de chamadas incorreto");
            return result;
        }
        const string evt = "evt_decisao", other = "evt_estorno";
        try
        {
            await fixture.Database.MigrateAsync();
            await AsaasProductionWebhookEnsaioTests.CriarTabelaRecepcaoAsync(fixture);
            await AsaasProductionFilaEnsaioTests.CriarTabelaFilaAsync(fixture);
            await CriarTabelaDecisaoAsync(fixture);
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Production"}, {dbId}, {account})");
            fixture.AddRange(plano, adesao, cliente, reserva);
            await fixture.SaveChangesAsync();

            var missing = await ReceiveAndReserve("evt_sem_cobranca", "PAYMENT_RECEIVED", "pay_missing");
            await Reject(() => Prepare(missing.EventoId, missing.LeaseId), "Evento sem cobranca local bloqueado");
            _ = await Use(x => x.ConcluirAsync(missing.EventoId, missing.LeaseId, default));
            var lease = await ReceiveAndReserve(evt, "PAYMENT_RECEIVED");
            await Reject(() => Prepare(evt, Guid.NewGuid()), "Lease alheio nao abre consulta");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET AmbienteAsaas='Sandbox' WHERE Id={reserva.Id}");
            await Reject(() => Prepare(evt, lease.LeaseId), "Cobranca Sandbox bloqueia consulta");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET AmbienteAsaas='Production' WHERE Id={reserva.Id}");
            var snapshot = await Prepare(evt, lease.LeaseId);
            Check(typeof(AsaasProductionFilaConsulta).GetConstructors().Length == 0 &&
                typeof(AsaasProductionEventoObservation).GetConstructors().Length == 0 &&
                typeof(AsaasProductionEventoObservation).GetProperties().All(x => !x.CanWrite),
                "Snapshot e recibo tipados sem construcao publica");

            Check(await Observe(snapshot, Payment(), false, 0, identity: Guid.NewGuid()) is null,
                "Identidade config divergente bloqueia antes de GET");
            Check(await Observe(snapshot, Payment(), false, 1, remote: RemoteAccount.Replace("account_synthetic", "account_other")) is null,
                "Conta remota divergente bloqueia pagamento");
            Check(await Observe(snapshot, Payment(reference: "pvh-other"), false, 2) is null, "Referencia divergente rejeitada");
            Check(await Observe(snapshot, Payment(customer: "cus_other"), false, 2) is null, "Cliente divergente rejeitado");
            Check(await Observe(snapshot, Payment(value: 89.91m), false, 2) is null, "Valor divergente rejeitado");
            Check(await Observe(snapshot, Payment(billing: "BOLETO"), false, 2) is null, "Meio divergente rejeitado");
            Check(await Observe(snapshot, Payment(deleted: true), false, 2) is null, "Pagamento excluido rejeitado");
            Check(await Observe(snapshot, Payment(id: "pay_other"), false, 2) is null, "Pagamento remoto divergente rejeitado");
            Check(await Observe(snapshot, Payment(status: "PENDING"), false, 2) is null, "Estado nao conciliavel bloqueado");
            Check(await Count() == 0, "Falhas nao gravam decisoes");

            var receipt = (await Observe(snapshot, Payment(), true, 2))!;
            await Reject(() => Use(x => x.RegistrarDecisaoAsync(receipt, default), Guid.NewGuid()), "Recibo de outra conta bloqueado");
            await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Sandbox' WHERE Id=1");
            await Reject(() => Register(receipt), "Marcador alterado apos GET bloqueia decisao");
            await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Production' WHERE Id=1");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET Valor=90.00 WHERE Id={reserva.Id}");
            await Reject(() => Register(receipt), "Valor local alterado apos GET bloqueia decisao");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET Valor=89.90 WHERE Id={reserva.Id}");
            var concurrent = await Task.WhenAll(Register(receipt), Register(receipt));
            Check(concurrent.Count(x => x) == 1 && await Count() == 1, "Decisao consultiva concorrente uma vez");
            var registered = await fixture.Database.SqlQueryRaw<DateTime>(
                "SELECT RegistradoEmUtc AS [Value] FROM dbo.AsaasProductionDecisaoEnsaio").SingleAsync();
            Check(!await Register(receipt) && await fixture.Database.SqlQueryRaw<DateTime>(
                "SELECT RegistradoEmUtc AS [Value] FROM dbo.AsaasProductionDecisaoEnsaio").SingleAsync() == registered,
                "Replay identico sem UPDATE");
            var originalTime = (await fixture.AsaasCobrancas.AsNoTracking().SingleAsync()).AtualizadoEmUtc;
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET AtualizadoEmUtc=DATEADD(SECOND,1,AtualizadoEmUtc) WHERE Id={reserva.Id}");
            var changedSnapshot = (await Observe(await Prepare(evt, lease.LeaseId), Payment(), true, 2))!;
            await Reject(() => Register(changedSnapshot), "Novo snapshot no mesmo lease nao substitui decisao existente");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET AtualizadoEmUtc={originalTime} WHERE Id={reserva.Id}");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasProductionFilaEnsaio SET LeaseAteUtc=DATEADD(SECOND,-5,SYSUTCDATETIME()) WHERE EventoId={evt}");
            await Reject(() => Register(receipt), "Lease expirado nao grava nem aceita replay");
            Check(await Use(x => x.RecuperarExpiradoAsync(evt, default)), "Recuperacao explicita preservada");
            var retry = (await Use(x => x.ReservarProximoAsync(default)))!;
            var retryReceipt = (await Observe(await Prepare(evt, retry.LeaseId), Payment(), true, 2))!;
            await Reject(() => Register(retryReceipt), "Outro lease nao substitui decisao existente");
            _ = await Use(x => x.ConcluirAsync(evt, retry.LeaseId, default));

            var refund = await ReceiveAndReserve(other, "PAYMENT_REFUNDED");
            var refundSnapshot = await Prepare(other, refund.LeaseId);
            Check(await Observe(refundSnapshot, Payment(), false, 2) is null, "Evento de estorno nao aceita RECEIVED");
            var refundReceipt = (await Observe(refundSnapshot, Payment("REFUNDED"), true, 2))!;
            Check(await Register(refundReceipt) && await Count() == 2, "Estorno observado somente como decisao consultiva");
            var state = await fixture.Database.SqlQuery<string>(
                $"SELECT Estado AS [Value] FROM dbo.AsaasProductionFilaEnsaio WHERE EventoId={other}").SingleAsync();
            Check(state == "Reservado" && await fixture.AsaasBaixas.CountAsync() == 0 &&
                await fixture.Pagamentos.CountAsync() == 0 &&
                (await fixture.AsaasCobrancas.AsNoTracking().SingleAsync()).CobrancaAsaasId == "pay_synthetic",
                "Nenhuma conclusao automatica, baixa, pagamento ou troca de vinculo");
            if (ledger)
            {
                await CriarTabelaLedgerAsync(fixture);
                Task<bool> Apply(AsaasProductionEventoObservation observation) =>
                    Use(x => x.AplicarLedgerEnsaioAsync(observation, default));
                Task<int> LedgerCount() => fixture.Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync();
                Task<decimal> Net() => fixture.Database.SqlQueryRaw<decimal>(
                    "SELECT COALESCE(SUM(CASE WHEN Operacao='BAIXA' THEN Valor ELSE -Valor END),0) AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync();
                async Task CompleteLease(AsaasProductionFilaEnsaioReserva item)
                {
                    if (!await Use(x => x.ConcluirAsync(item.EventoId, item.LeaseId, default)))
                        throw new Exception("FAIL: concluir lease da fixture");
                }
                async Task<(AsaasProductionFilaEnsaioReserva Lease, AsaasProductionEventoObservation Receipt)> NewDecision(
                    string id, string tipo, string status, bool register)
                {
                    var item = await ReceiveAndReserve(id, tipo);
                    var observation = (await Observe(await Prepare(id, item.LeaseId), Payment(status), true, 2))!;
                    if (register && !await Register(observation))
                        throw new Exception("FAIL: nova decisao da fixture");
                    return (item, observation);
                }

                await Reject(() => Apply(refundReceipt), "Estorno sem baixa anterior bloqueado");
                Check(await LedgerCount() == 0, "Estorno fora de ordem nao grava ledger");
                await CompleteLease(refund);
                await Reject(() => ReceiveAndReserve("evt_parcial", "PAYMENT_PARTIALLY_REFUNDED"),
                    "Estorno parcial nao equivale a estorno integral");
                var confirm = await NewDecision("evt_baixa", "PAYMENT_CONFIRMED", "CONFIRMED", false);
                await Reject(() => Apply(confirm.Receipt), "GET sem decisao persistida nao autoriza ledger");
                Check(await Register(confirm.Receipt), "Decisao de confirmacao persistida antes do ledger");
                await Reject(() => Use(x => x.AplicarLedgerEnsaioAsync(confirm.Receipt, default), Guid.NewGuid()),
                    "Marcador de conta divergente bloqueia ledger");
                await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Sandbox' WHERE Id=1");
                await Reject(() => Apply(confirm.Receipt), "Marcador Sandbox alterado bloqueia ledger");
                await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Production' WHERE Id=1");
                await fixture.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.AsaasCobrancaVinculo SET Valor=90.00 WHERE Id={reserva.Id}");
                await Reject(() => Apply(confirm.Receipt), "Valor local alterado bloqueia ledger");
                await fixture.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.AsaasCobrancaVinculo SET Valor=89.90 WHERE Id={reserva.Id}");
                var signature = await fixture.Database.SqlQuery<string>(
                    $"SELECT SnapshotHash AS [Value] FROM dbo.AsaasProductionDecisaoEnsaio WHERE EventoId={confirm.Lease.EventoId}").SingleAsync();
                var otherHash = new string(signature[0] == 'A' ? 'B' : 'A', 64);
                await fixture.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.AsaasProductionDecisaoEnsaio SET SnapshotHash={otherHash} WHERE EventoId={confirm.Lease.EventoId}");
                await Reject(() => Apply(confirm.Receipt), "Decisao adulterada bloqueia ledger");
                await fixture.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.AsaasProductionDecisaoEnsaio SET SnapshotHash={signature} WHERE EventoId={confirm.Lease.EventoId}");
                Check(await LedgerCount() == 0, "Rejeicoes preservam ledger vazio");

                await fixture.Database.ExecuteSqlRawAsync("""
                    CREATE TRIGGER dbo.AsaaSLedgerEnsaioFalha ON dbo.AsaasProductionLedgerEnsaio
                    AFTER INSERT AS BEGIN SET NOCOUNT ON; THROW 51000, 'Falha sintetica', 1; END;
                    """);
                try
                {
                    _ = await Apply(confirm.Receipt);
                    throw new Exception("FAIL: gatilho de rollback deveria falhar");
                }
                catch (Microsoft.Data.SqlClient.SqlException e) when (e.Number == 51000)
                { Console.WriteLine("PASS: falha SQL sintetica reverte tentativa"); }
                finally { await fixture.Database.ExecuteSqlRawAsync("DROP TRIGGER dbo.AsaaSLedgerEnsaioFalha"); }
                Check(await LedgerCount() == 0, "Rollback nao deixa lancamento parcial");

                var applied = await Task.WhenAll(Apply(confirm.Receipt), Apply(confirm.Receipt));
                Check(applied.Count(x => x) == 1 && await LedgerCount() == 1 && await Net() == 89.90m,
                    "Baixa integral concorrente uma vez no ledger de ensaio");
                var ledgerTime = await fixture.Database.SqlQueryRaw<DateTime>(
                    "SELECT RegistradoEmUtc AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync();
                Check(!await Apply(confirm.Receipt) && await fixture.Database.SqlQueryRaw<DateTime>(
                    "SELECT RegistradoEmUtc AS [Value] FROM dbo.AsaasProductionLedgerEnsaio").SingleAsync() == ledgerTime,
                    "Replay exato nao altera historico");
                await fixture.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.AsaasProductionFilaEnsaio SET LeaseAteUtc=DATEADD(SECOND,-5,SYSUTCDATETIME()) WHERE EventoId={confirm.Lease.EventoId}");
                await Reject(() => Apply(confirm.Receipt), "Lease expirado impede replay do ledger");
                Check(await Use(x => x.RecuperarExpiradoAsync(confirm.Lease.EventoId, default)),
                    "Recuperacao explicita apos teste de expiracao");
                var renewed = (await Use(x => x.ReservarProximoAsync(default)))!;
                await CompleteLease(renewed);

                var duplicate = await NewDecision("evt_baixa_repetida", "PAYMENT_RECEIVED", "RECEIVED", true);
                Check(!await Apply(duplicate.Receipt) && await LedgerCount() == 1 && await Net() == 89.90m,
                    "Outro evento da mesma cobranca nao duplica baixa");
                await CompleteLease(duplicate.Lease);
                var progress = await NewDecision("evt_estorno_pendente", "PAYMENT_REFUND_IN_PROGRESS", "REFUND_REQUESTED", true);
                Check(!await Apply(progress.Receipt) && await LedgerCount() == 1 && await Net() == 89.90m,
                    "Estorno pendente preserva valor integral");
                await CompleteLease(progress.Lease);

                var reverse = await NewDecision("evt_estorno_integral", "PAYMENT_REFUNDED", "REFUNDED", true);
                await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasProductionLedgerEnsaio SET Valor=1.00 WHERE Operacao='BAIXA'");
                await Reject(() => Apply(reverse.Receipt), "Drift do valor original impede estorno");
                await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasProductionLedgerEnsaio SET Valor=89.90 WHERE Operacao='BAIXA'");
                await fixture.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.AsaasProductionLedgerEnsaio SET ClienteVinculoId={Guid.NewGuid()} WHERE Operacao='BAIXA'");
                await Reject(() => Apply(reverse.Receipt), "Drift do responsavel original impede estorno");
                await fixture.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.AsaasProductionLedgerEnsaio SET ClienteVinculoId={cliente.Id} WHERE Operacao='BAIXA'");
                var reversed = await Task.WhenAll(Apply(reverse.Receipt), Apply(reverse.Receipt));
                Check(reversed.Count(x => x) == 1 && await LedgerCount() == 2 && await Net() == 0m,
                    "Estorno total concorrente conserva baixa original e saldo zero");
                Check(!await Apply(reverse.Receipt) && await LedgerCount() == 2,
                    "Replay de estorno nao duplica historico");
                await CompleteLease(reverse.Lease);
                var reverseAgain = await NewDecision("evt_estorno_repetido", "PAYMENT_REFUND_IN_PROGRESS", "REFUNDED", true);
                Check(!await Apply(reverseAgain.Receipt) && await LedgerCount() == 2 && await Net() == 0m,
                    "Outro evento de estorno nao excede valor");
                await CompleteLease(reverseAgain.Lease);
                var lateConfirm = await NewDecision("evt_baixa_tardia", "PAYMENT_RECEIVED", "RECEIVED", true);
                Check(!await Apply(lateConfirm.Receipt) && await LedgerCount() == 2 && await Net() == 0m,
                    "Confirmacao tardia nao reabre baixa estornada");
                Check(await fixture.AsaasBaixas.CountAsync() == 0 && await fixture.Pagamentos.CountAsync() == 0 &&
                    (await fixture.IntencoesVenda.AsNoTracking().SingleAsync()).Status == StatusIntencaoVenda.AguardandoPagamento &&
                    (await fixture.AsaasCobrancas.AsNoTracking().SingleAsync()).CobrancaAsaasId == "pay_synthetic",
                    "Ledger sintetico nao altera pagamentos, baixas, adesao ou vinculo operacional");
            }
        }
        finally { await fixture.Database.EnsureDeletedAsync(); }
    }
}