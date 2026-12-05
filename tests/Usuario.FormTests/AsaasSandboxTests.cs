using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;

internal static class AsaasSandboxTests
{
    public static async Task Run()
    {
        var fake = new FakeHandler();
        using var http = new HttpClient(fake);
        IConfiguration Config(bool enabled, string env, string key) => new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Asaas:Enabled"] = enabled.ToString(), ["Asaas:Environment"] = env,
                ["Asaas:ApiKey"] = key }).Build();

        async Task Blocked(IConfiguration config, string label)
        {
            try
            {
                using var _ = await new AsaasSandboxConsultaClient(http, config).ConsultarCobrancaAsync("pay_teste", CancellationToken.None);
                throw new Exception("FAIL: " + label);
            }
            catch (InvalidOperationException) { Console.WriteLine("PASS: " + label); }
        }

        await Blocked(Config(false, "Sandbox", "chave-teste"), "Asaas permanece desligado por padrao");
        await Blocked(Config(true, "Production", "chave-teste"), "Asaas bloqueia consultas fora do Sandbox");
        await Blocked(Config(true, "Sandbox", ""), "Asaas exige credencial protegida");
        Check(fake.RequestCount == 0, "Asaas bloqueado nao envia requisicoes");
        try
        {
            using var _ = await new AsaasSandboxConsultaClient(http, Config(true, "Sandbox", "chave-teste"))
                .ConsultarCobrancaAsync("../../fora", CancellationToken.None);
            throw new Exception("FAIL: Asaas rejeita identificador inseguro");
        }
        catch (ArgumentException) { Console.WriteLine("PASS: Asaas rejeita identificador inseguro"); }
        using var json = await new AsaasSandboxConsultaClient(http, Config(true, "Sandbox", "chave-teste"))
            .ConsultarCobrancaAsync("pay_teste", CancellationToken.None);
        Check(json.RootElement.GetProperty("id").GetString() == "pay_teste", "Asaas interpreta resposta de consulta");
        Check(fake.RequestCount == 1, "Asaas faz apenas a consulta solicitada");
        Check(fake.LastUrl == "https://api-sandbox.asaas.com/v3/payments/pay_teste", "Asaas usa URL Sandbox oficial");
        Check(fake.Method == "GET" && fake.Token == "chave-teste" && fake.UserAgent.Contains("PVHSAUDE"),
            "Asaas envia metodo GET, access_token e User-Agent");
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public string LastUrl { get; private set; } = "";
        public string Method { get; private set; } = "";
        public string Token { get; private set; } = "";
        public string UserAgent { get; private set; } = "";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            LastUrl = request.RequestUri?.ToString() ?? "";
            Method = request.Method.Method;
            Token = request.Headers.GetValues("access_token").Single();
            UserAgent = request.Headers.UserAgent.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"id\":\"pay_teste\",\"status\":\"PENDING\"}", Encoding.UTF8, "application/json")
            });
        }
    }
}
