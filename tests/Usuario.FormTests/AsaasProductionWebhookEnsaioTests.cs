using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;

internal static class AsaasProductionWebhookEnsaioTests
{
    internal const string Token = "PVHSAUDE_TESTE_WEBHOOK_PRODUCTION_NAO_SECRET_2026";
    internal const string Body = """
        {"id":"evt_synthetic","event":"PAYMENT_RECEIVED","environment":"Production","payment":{"id":"pay_synthetic","environment":"Production","note":"NON_PERSISTED_SYNTHETIC"}}
        """;

    // Tabela exclusivamente de fixture, sem migration/entidade/consumidor operacional.
    internal static Task CriarTabelaRecepcaoAsync(Context fixture) =>
        fixture.Database.ExecuteSqlRawAsync("""
            CREATE TABLE dbo.AsaasProductionEventoEnsaio (
                EventoId nvarchar(150) COLLATE Latin1_General_100_CI_AS NOT NULL PRIMARY KEY,
                Tipo nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
                CobrancaId nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
                PayloadHash char(64) COLLATE Latin1_General_100_BIN2 NOT NULL
            );
            """);
    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or
                JsonException or AsaasWebhookIdConflitanteException)
            { Console.WriteLine("PASS: " + label); return; }
            throw new Exception("FAIL: " + label);
        }

        static async Task Conflict(Func<Task> action, string label)
        {
            try { await action(); }
            catch (AsaasWebhookIdConflitanteException)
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
        async Task<bool> Receive(string body, string? token = Token, Guid? dbIdentity = null,
            Guid? accountIdentity = null, DbContextOptions<Context>? target = null)
        {
            await using var ctx = new Context(target ?? options, null!);
            return await new AsaasProductionWebhookEnsaioStore(ctx, dbIdentity ?? dbId, accountIdentity ?? account)
                .ReceberAsync(token, Encoding.UTF8.GetBytes(body), default);
        }
        async Task<int> Count() => await fixture.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionEventoEnsaio").SingleAsync();
        try
        {
            await fixture.Database.MigrateAsync();
            await CriarTabelaRecepcaoAsync(fixture);

            var external = new DbContextOptionsBuilder<Context>().UseSqlServer(
                "Server=example.invalid;Database=" + database + ";Integrated Security=True;Connect Timeout=1").Options;
            await Reject(() => Receive(Body, target: external), "Destino externo bloqueado");
            await Reject(() => Receive(Body), "Marcador ausente bloqueia recepcao");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Sandbox"}, {dbId}, {account})");
            await Reject(() => Receive(Body), "Marcador Sandbox bloqueia recepcao");
            await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Production' WHERE Id=1");
            await Reject(() => Receive(Body, dbIdentity: Guid.NewGuid()), "Banco divergente bloqueado");
            await Reject(() => Receive(Body, accountIdentity: Guid.NewGuid()), "Conta divergente bloqueada");
            await Reject(() => Receive(Body, token: null), "Token ausente bloqueado");
            await Reject(() => Receive(Body, token: Token + "-wrong"), "Token incorreto bloqueado");
            await Reject(() => Receive(Body, token: new string('x', 256)), "Token excessivo bloqueado");
            await Reject(() => Receive(new string(' ', 32769)), "Payload excessivo bloqueado");
            await Reject(() => Receive("{malformed"), "JSON malformado bloqueado");
            await Reject(() => Receive(Body + "{}"), "JSON extra bloqueado");
            await Reject(() => Receive(Body.Replace("\"id\":\"evt_synthetic\"", "\"id\":\"evt_synthetic\",\"id\":\"evt_synthetic\"")),
                "Campo duplicado na raiz bloqueado");
            await Reject(() => Receive(Body.Replace("\"id\":\"pay_synthetic\"", "\"id\":\"pay_synthetic\",\"id\":\"pay_synthetic\"")),
                "Campo duplicado aninhado bloqueado");
            await Reject(() => Receive(Body.Replace("PAYMENT_RECEIVED", "PAYMENT_CREATED")), "Evento desconhecido bloqueado");
            await Reject(() => Receive(Body.Replace("evt_synthetic", "evt_bad id")), "Identificador evento invalido bloqueado");
            await Reject(() => Receive(Body.Replace("evt_synthetic", "pay_synthetic")), "Prefixo evento invalido bloqueado");
            await Reject(() => Receive(Body.Replace("pay_synthetic", "cus_synthetic")), "Prefixo pagamento invalido bloqueado");
            await Reject(() => Receive(Body.Replace("\"environment\":\"Production\"", "\"environment\":\"Sandbox\"")),
                "Ambiente divergente bloqueado");
            await Reject(() => Receive(Body.Replace("\"id\":\"pay_synthetic\",\"environment\":\"Production\"", "\"id\":\"pay_synthetic\",\"environment\":\"Sandbox\"")),
                "Ambiente aninhado divergente bloqueado");
            Check(await Count() == 0, "Rejeicoes nao persistem recibos");

            var concurrent = await Task.WhenAll(Receive(Body), Receive(Body));
            Check(concurrent.Count(x => x) == 1 && await Count() == 1, "Concorrencia insere recibo uma vez");
            const string reordered = """
                { "payment": { "note":"NON_PERSISTED_SYNTHETIC", "environment":"Production", "id":"pay_synthetic" },
                  "environment":"Production", "event":"PAYMENT_RECEIVED", "id":"evt_synthetic" }
                """;
            Check(!await Receive(reordered) && await Count() == 1, "Fingerprint idempotente para ordem e whitespace");
            await Conflict(() => Receive(Body.Replace("NON_PERSISTED_SYNTHETIC", "OTHER_SYNTHETIC")), "Mesmo id e payload diferente conflitam");
            await Conflict(() => Receive(Body.Replace("evt_synthetic", "evt_SYNTHETIC")), "Alias por caixa do evento conflita");
            await Conflict(() => Receive(Body.Replace("pay_synthetic", "pay_other")), "Mesmo evento com outro pagamento conflita");
            await Conflict(() => Receive(Body.Replace("PAYMENT_RECEIVED", "PAYMENT_CONFIRMED")), "Mesmo evento com outro tipo conflita");
            Check(await Count() == 1, "Conflitos preservam recibo inicial");
            foreach (var (index, tipo) in new[] { "PAYMENT_CONFIRMED", "PAYMENT_REFUNDED", "PAYMENT_REFUND_IN_PROGRESS" }.Index())
                Check(await Receive(Body.Replace("evt_synthetic", "evt_extra_" + index).Replace("PAYMENT_RECEIVED", tipo)),
                    "Evento conhecido recebido sem efeito financeiro " + tipo);
            Check(await Count() == 4 && !await fixture.AsaasEventos.AnyAsync() &&
                !await fixture.AsaasEventosRecepcao.AnyAsync() && !await fixture.AsaasEventosFila.AnyAsync() &&
                !await fixture.AsaasBaixas.AnyAsync() && !await fixture.Pagamentos.AnyAsync(),
                "Somente recibos minimos; sem inbox Sandbox, fila, baixa ou pagamento");
            var hash = await fixture.Database.SqlQueryRaw<string>(
                "SELECT PayloadHash AS [Value] FROM dbo.AsaasProductionEventoEnsaio WHERE EventoId='evt_synthetic'").SingleAsync();
            Check(hash.Length == 64 && hash.All(Uri.IsHexDigit), "Recibo contem apenas fingerprint");
        }
        finally
        {
            await fixture.Database.EnsureDeletedAsync();
        }
    }
}