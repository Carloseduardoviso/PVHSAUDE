using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;

internal static class AsaasReadProbeTests
{
    private static IConfiguration Config(bool enabled = true, string ambiente = "Sandbox", bool probe = true, string key = "simulada") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Enabled"] = enabled.ToString(),
            ["Asaas:Environment"] = ambiente,
            ["Asaas:SandboxReadProbeEnabled"] = probe.ToString(),
            ["Asaas:ApiKey"] = key
        }).Build();

    public static async Task Run()
    {
        static void Check(bool ok, string description)
        {
            if (!ok) throw new Exception("FAIL: " + description);
            Console.WriteLine("PASS: " + description);
        }

        var fake = new Handler();
        using var http = new HttpClient(fake);
        foreach (var settings in new[] {
            Config(probe: false), Config(enabled: false),
            Config(ambiente: "Production"), Config(key: "")
        })
        {
            try
            {
                _ = await new AsaasSandboxOperacoesClient(http, settings)
                    .VerificarConexaoSomenteLeituraAsync(default);
                throw new Exception("FAIL: Leitura insegura");
            }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Bloqueio antes do HTTP"); }
        }
        Check(fake.Calls == 0, "Flag, ambiente, opt-in e chave obrigatorios");
        fake.Response = """{"object":"list","hasMore":false,"totalCount":0,"limit":1,"offset":0,"data":[]}""";
        Check(await new AsaasSandboxOperacoesClient(http, Config())
            .VerificarConexaoSomenteLeituraAsync(default), "Consulta autenticada interpreta listagem vazia");
        Check(fake.Calls == 1 && fake.Method == "GET" &&
            fake.Url == "https://api-sandbox.asaas.com/v3/customers?limit=1&offset=0" &&
            fake.Auth == "simulada" && fake.Agent.Contains("PVHSAUDE"),
            "Somente GET Sandbox com access_token e User-Agent");
        fake.Response = """{"id":"cus_invalido"}""";
        Check(!await new AsaasSandboxOperacoesClient(http, Config())
            .VerificarConexaoSomenteLeituraAsync(default), "Resposta fora do formato nao valida conexao");
        fake.Code = HttpStatusCode.Unauthorized;
        try
        {
            _ = await new AsaasSandboxOperacoesClient(http, Config())
                .VerificarConexaoSomenteLeituraAsync(default);
            throw new Exception("FAIL: Token negado");
        }
        catch (HttpRequestException) { Console.WriteLine("PASS: Credencial negada nao aparece como sucesso"); }
    }

    public static async Task RunLive()
    {
        // Esta opcao so executa mediante invocacao explicita. Sem abrir a API,
        // conectar a banco, usar POST ou exibir a chave ou dados pessoais.
        var secrets = new ConfigurationBuilder()
            .AddUserSecrets("PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418")
            .AddEnvironmentVariables()
            .Build();
        if (secrets["Asaas:ApiKey"] is not { } chave ||
            !chave.StartsWith("$aact_hmlg_", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("PENDENTE: chave exclusiva Sandbox ausente ou invalida.");
        }
        IConfiguration settings = new ConfigurationBuilder()
            .AddConfiguration(secrets)
            .AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["Asaas:Environment"] = "Sandbox", ["Asaas:Enabled"] = "true",
                ["Asaas:SandboxReadProbeEnabled"] = "true",
                ["Asaas:SandboxWritesEnabled"] = "false"
            }).Build();
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(20) };
        try
        {
            var valid = await new AsaasSandboxOperacoesClient(http, settings)
                .VerificarConexaoSomenteLeituraAsync(default);
            Console.WriteLine(valid
                ? "PASS: autenticacao Sandbox validada por consulta GET somente leitura."
                : "FALHA: formato da resposta Sandbox inesperado.");
            if (!valid) throw new InvalidOperationException("Resposta invalida.");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine("FALHA de conexao/autenticacao Sandbox: HTTP " +
                (ex.StatusCode.HasValue ? ((int)ex.StatusCode.Value).ToString() : "sem resposta"));
            throw new InvalidOperationException("Diagnostico GET nao aprovado.");
        }
    }

    private sealed class Handler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string Method { get; private set; } = "";
        public string Url { get; private set; } = "";
        public string Agent { get; private set; } = "";
        public string Auth { get; private set; } = "";
        public HttpStatusCode Code { get; set; } = HttpStatusCode.OK;
        public string Response { get; set; } = "{}";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Method = request.Method.Method;
            Url = request.RequestUri?.AbsoluteUri ?? "";
            Agent = request.Headers.UserAgent.ToString();
            Auth = request.Headers.GetValues("access_token").Single();
            return Task.FromResult(new HttpResponseMessage(Code)
            { Content = new StringContent(Response, Encoding.UTF8, "application/json") });
        }
    }
}
