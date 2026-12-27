using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;

internal static class AsaasSandboxFinanceiroStrictTests
{
    internal const string Key = "$aact_hmlg_PVHSAUDE_FIXTURE_NAO_SECRET";
    internal const string RemoteAccount = "account_fixture";
    internal static readonly Guid DbIdentity = Guid.Parse("8c7ad4e1-ec4b-4af6-9f84-1fa8fcc058b2");
    internal static readonly Guid AccountIdentity = Guid.Parse("34cf7177-a1ce-4625-9a45-235f08e28ada");
    internal const string AccountJson = """
        {"id":"account_fixture","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}
        """;
    internal static IConfiguration Config(Dictionary<string,string?> values)
    {
        values["Asaas:ApiKey"] = Key;
        values["Asaas:DatabaseIdentity"] = DbIdentity.ToString();
        values["Asaas:Sandbox:AccountIdentity"] = AccountIdentity.ToString();
        values["Asaas:Sandbox:RemoteAccountId"] = RemoteAccount;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
    internal static Task<int> Mark(Context db) => db.Database.ExecuteSqlInterpolatedAsync(
        $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Sandbox"}, {DbIdentity}, {AccountIdentity})");
    internal static bool IsAccount(HttpRequestMessage request) => request.RequestUri?.AbsolutePath == "/v3/myAccount/status/";
    internal static HttpResponseMessage AccountResponse() => Reply(AccountJson);
    internal static HttpResponseMessage Reply(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    internal static string List(string item) => "{\"object\":\"list\",\"hasMore\":false,\"limit\":2,\"offset\":0,\"totalCount\":1,\"data\":[" + item + "]}";
    internal static string Payment(string id, string reference, string status, decimal value, string customer, string method = "PIX") =>
        JsonSerializer.Serialize(new { id, externalReference = reference, status, value, customer, billingType = method, deleted = false });
    private sealed class Handler(string page, string account = AccountJson, Action? afterAccount = null, Action? afterPayment = null) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (request.Method != HttpMethod.Get || request.RequestUri?.Host != "api-sandbox.asaas.com" ||
                request.RequestUri.Scheme != "https" || request.RequestUri.Port != 443 ||
                !request.Headers.TryGetValues("access_token", out var keys) || keys.Single() != Key)
                throw new Exception("FAIL: transporte Sandbox divergente");
            Calls++;
            if (Calls == 1 && IsAccount(request))
            {
                afterAccount?.Invoke();
                return Task.FromResult(Reply(account));
            }
            if (Calls == 2 && request.RequestUri.AbsolutePath == "/v3/payments" &&
                request.RequestUri.Query.Contains("limit=2&offset=0",StringComparison.Ordinal))
            {
                afterPayment?.Invoke();
                return Task.FromResult(Reply(page));
            }
            throw new Exception("FAIL: consulta financeira nao prevista");
        }
    }
    internal sealed class AgingClock : TimeProvider
    {
        private int samples;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Increment(ref samples) <= 2 ? 0 : TimeSpan.FromSeconds(31).Ticks;
    }
    private sealed class FakeClock : TimeProvider
    {
        public long Timestamp { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Timestamp;
    }
    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static IConfiguration Settings() => Config(new()
        {
            ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true", ["Asaas:SandboxFinancialPostingEnabled"] = "true"
        });
        var reference = "pvh-" + Guid.NewGuid().ToString("N");
        var item = Payment("pay_fixture",reference,"RECEIVED",49.90m,"cus_fixture");
        var valid = List(item);
        foreach (var meio in new[] {"PIX","BOLETO","CREDIT_CARD"})
        {
            using var handler = new Handler(List(Payment("pay_fixture",reference,"RECEIVED",49.90m,"cus_fixture",meio)));
            using var http = new HttpClient(handler);
            var observed = await new AsaasSandboxOperacoesClient(http,Settings()).BuscarCobrancaFinanceiraAsync(reference,default);
            Check(observed?.Pagamento.Meio == meio && observed.Pagamento.Valor == 49.90m && handler.Calls == 2,
                "GET financeiro estrito valido " + meio);
        }
        var cases = new (string Label, string Page)[]
        {
            ("hasMore ausente",valid.Replace("\"hasMore\":false,","")),
            ("hasMore texto",valid.Replace("\"hasMore\":false","\"hasMore\":\"false\"")),
            ("hasMore true",valid.Replace("\"hasMore\":false","\"hasMore\":true")),
            ("objeto divergente",valid.Replace("\"object\":\"list\"","\"object\":\"payment\"")),
            ("limit divergente",valid.Replace("\"limit\":2","\"limit\":3")),
            ("offset divergente",valid.Replace("\"offset\":0","\"offset\":1")),
            ("totalCount divergente",valid.Replace("\"totalCount\":1","\"totalCount\":2")),
            ("duas correspondencias",valid.Replace("["+item+"]","["+item+","+item+"]").Replace("\"totalCount\":1","\"totalCount\":2")),
            ("deleted ausente",valid.Replace(",\"deleted\":false","")),
            ("deleted true",valid.Replace("\"deleted\":false","\"deleted\":true")),
            ("deleted texto",valid.Replace("\"deleted\":false","\"deleted\":\"false\"")),
            ("meio ausente",valid.Replace(",\"billingType\":\"PIX\"","")),
            ("meio desconhecido",valid.Replace("\"billingType\":\"PIX\"","\"billingType\":\"UNDEFINED\"")),
            ("pagador ausente",valid.Replace(",\"customer\":\"cus_fixture\"","")),
            ("ID pagamento invalido",valid.Replace("\"pay_fixture\"","\"invalid\"")),
            ("ID cliente invalido",valid.Replace("\"cus_fixture\"","\"invalid\"")),
            ("valor invalido",valid.Replace("49.90","-1")),
            ("valor fracionado",valid.Replace("49.90","49.901")),
            ("referencia divergente",valid.Replace(reference,"pvh-"+Guid.NewGuid().ToString("N"))),
            ("status desconhecido",valid.Replace("\"RECEIVED\"","\"UNKNOWN\"")),
            ("propriedade duplicada",valid.Replace("\"deleted\":false","\"deleted\":false,\"deleted\":false")),
        };
        foreach (var (label,page) in cases)
        {
            using var handler = new Handler(page);
            using var http = new HttpClient(handler);
            var client = new AsaasSandboxOperacoesClient(http,Settings());
            try { Check(await client.BuscarCobrancaFinanceiraAsync(reference,default) is null,label); }
            catch (Exception e) when (e is InvalidOperationException or JsonException or ArgumentException)
            { Console.WriteLine("PASS: " + label); }
            Check(handler.Calls == 2, "Sem retry " + label);
        }
        using(var handler = new Handler(valid,AccountJson.Replace(RemoteAccount,"account_wrong")))
        using(var http = new HttpClient(handler))
        {
            try { Check(await new AsaasSandboxOperacoesClient(http,Settings()).BuscarCobrancaFinanceiraAsync(reference,default) is null,"Conta divergente"); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Conta divergente"); }
            Check(handler.Calls == 1,"Conta divergente sem consulta de pagamento");
        }
        foreach (var seconds in new[] {29,30,31,-1})
        {
            var clock = new FakeClock();
            using var handler = new Handler(valid,afterPayment:()=>clock.Timestamp = TimeSpan.FromSeconds(seconds).Ticks);
            using var http = new HttpClient(handler);
            var client = new AsaasSandboxOperacoesClient(http,Settings(),clock);
            bool accepted;
            try { accepted = await client.BuscarCobrancaFinanceiraAsync(reference,default) is not null; }
            catch (InvalidOperationException) { accepted = false; }
            Check(accepted == (seconds is >= 0 and <= 30) && handler.Calls == 2,
                "Limite monotono de observacao financeira " + seconds);
        }
        var drift = Settings();
        using(var handler = new Handler(valid,afterAccount:()=>drift["Asaas:Sandbox:RemoteAccountId"]="account_changed"))
        using(var http = new HttpClient(handler))
        {
            try { Check(await new AsaasSandboxOperacoesClient(http,drift).BuscarCobrancaFinanceiraAsync(reference,default) is null,"Drift de identidade"); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Drift de identidade"); }
            Check(handler.Calls == 1,"Drift sem consulta pagamento");
        }
    }
}