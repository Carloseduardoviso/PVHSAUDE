using System.Net;
using System.Text;
using System.Text.Json;

internal static class AsaasSandboxDiagnosticsTests
{
    private sealed class FakeHandler(params (HttpStatusCode Code, string Body)[] replies) : HttpMessageHandler
    {
        private int index;
        internal int Requests;
        internal List<string> Routes = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            if (request.Method != HttpMethod.Get || request.RequestUri?.Host != "api-sandbox.asaas.com" ||
                request.RequestUri.Scheme != "https" ||
                !request.RequestUri.AbsolutePath.StartsWith("/v3/", StringComparison.Ordinal) ||
                !request.Headers.Contains("access_token") || index >= replies.Length)
                throw new InvalidOperationException("Requisicao inesperada");
            Routes.Add(request.RequestUri.PathAndQuery);
            var reply = replies[index++];
            return Task.FromResult(new HttpResponseMessage(reply.Code)
            {
                Content = new StringContent(reply.Body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    internal static async Task<bool> RunAsync()
    {
        var valid = Parse("""
        {"Asaas:Enabled":"true","Asaas:Environment":"Sandbox",
        "Asaas:Sandbox:ApiKey":"$aact_hmlg_MOCK_NAO_E_REAL",
        "Asaas:Sandbox:RemoteAccountId":"acc_sandbox_teste_123",
        "Asaas:SandboxWritesEnabled":"false",
        "Asaas:SandboxFinancialPostingEnabled":"false","Asaas:SandboxWorkerEnabled":"false"}
        """);
        var denied = Parse("""
        {"Asaas:Enabled":"true","Asaas:Environment":"Production",
        "Asaas:Sandbox:ApiKey":"$aact_prod_MOCK_NAO_E_REAL",
        "Asaas:SandboxWritesEnabled":"false",
        "Asaas:SandboxFinancialPostingEnabled":"false","Asaas:SandboxWorkerEnabled":"false"}
        """);
        var tests = new List<(string Name, string Pages, bool Expected)>
        {
            ("Lista vazia e completa", """[{"data":[],"hasMore":false}]""", true),
            ("Webhook inativo", """[{"data":[{"id":"whk_inativo","url":"https://exemplo.invalid/webhook","enabled":false,"interrupted":false}],"hasMore":false}]""",true),
            ("Ativo fora de ID local", """[{"data":[{"id":"whk_ativo","url":"https://teste.trycloudflare.com/webhook","enabled":true,"interrupted":false}],"hasMore":false}]""",false),
            ("Pagina vazia incompleta", """[{"data":[],"hasMore":true}]""",false),
            ("Marcador ausente", """[{"data":[]}]""",false),
            ("Marcador invalido", """[{"data":[],"hasMore":"false"}]""",false),
            ("Estado enabled ausente", """[{"data":[{"id":"whk_sem_enabled","url":"https://exemplo.invalid/webhook","interrupted":false}],"hasMore":false}]""",false),
            ("Estado interrupted ausente", """[{"data":[{"id":"whk_sem_interrupted","url":"https://exemplo.invalid/webhook","enabled":false}],"hasMore":false}]""",false),
            ("Duas paginas com ativo na segunda", """[{"data":[{"id":"whk_um","url":"https://exemplo.invalid/webhook","enabled":false,"interrupted":false}],"hasMore":true},{"data":[{"id":"whk_dois","url":"https://exemplo.invalid/webhook","enabled":true,"interrupted":false}],"hasMore":false}]""",false),
            ("Fila interrompida bloqueia encerramento", """[{"data":[{"id":"whk_interrompido","url":"https://exemplo.invalid/webhook","enabled":false,"interrupted":true}],"hasMore":false}]""",false),
            ("Booleano enabled em texto", """[{"data":[{"id":"whk_texto","url":"https://exemplo.invalid/webhook","enabled":"false","interrupted":false}],"hasMore":false}]""",false),
            ("URL ausente", """[{"data":[{"id":"whk_sem_url","enabled":false,"interrupted":false}],"hasMore":false}]""",false),
            ("ID ausente", """[{"data":[{"url":"https://exemplo.invalid/webhook","enabled":false,"interrupted":false}],"hasMore":false}]""",false),
            ("Falha de rede simulada", "[]",false),
        };
        int passed = 0;
        foreach (var (name, pagesJson, expected) in tests)
        {
            var pages = Parse(pagesJson);
            bool result = pages.ValueKind == JsonValueKind.Array &&
                AsaasSandboxDiagnostics.VerifyWebhookPages(pages.EnumerateArray().ToArray(),true,null,out _);
            if (result != expected) { Console.WriteLine("FAIL: " + name); return false; }
            Console.WriteLine("PASS: " + name); passed++;
        }

        if (AsaasSandboxDiagnostics.AuthorizedKey(valid) is null ||
            AsaasSandboxDiagnostics.AuthorizedKey(denied) is not null)
            return false;
        Console.WriteLine("PASS: chave Sandbox aceita e Production recusada"); passed++;

        var mock1 = new FakeHandler((HttpStatusCode.OK, """{"id":"acc_sandbox_teste_123"}"""));
        using (var http = AsaasSandboxDiagnostics.CreateClient(mock1))
            if (!await AsaasSandboxDiagnostics.CheckAccountAsync(http, valid, CancellationToken.None) ||
                mock1.Requests != 1 || mock1.Routes[0] != "/v3/myAccount/status/") return false;
        Console.WriteLine("PASS: identidade GET no host permitido"); passed++;

        var mock2 = new FakeHandler((HttpStatusCode.OK, """{"id":"acc_outra_conta"}"""));
        using (var http = AsaasSandboxDiagnostics.CreateClient(mock2))
            if (await AsaasSandboxDiagnostics.CheckAccountAsync(http, valid, CancellationToken.None)) return false;
        Console.WriteLine("PASS: identidade remota divergente bloqueada"); passed++;

        var mock3 = new FakeHandler((HttpStatusCode.OK, """{"id":"acc_sandbox_teste_123"}"""));
        using (var http = AsaasSandboxDiagnostics.CreateClient(mock3))
            if (await AsaasSandboxDiagnostics.CheckAccountAsync(http, denied, CancellationToken.None) ||
                mock3.Requests != 0) return false;
        Console.WriteLine("PASS: Production bloqueada antes do HTTP"); passed++;

        var mock4 = new FakeHandler((HttpStatusCode.OK, """{"data":[],"hasMore":false}"""));
        using (var http = AsaasSandboxDiagnostics.CreateClient(mock4))
            if (!await AsaasSandboxDiagnostics.CheckWebhooksAsync(http, valid,true,null,CancellationToken.None) ||
                mock4.Requests != 1 || mock4.Routes[0] != "/v3/webhooks?limit=100&offset=0") return false;
        Console.WriteLine("PASS: webhooks GET somente leitura"); passed++;

        var mock5 = new FakeHandler((HttpStatusCode.OK, """{"data":[{"id":"whk_um","url":"https://exemplo.invalid/webhook","enabled":false,"interrupted":false}],"hasMore":true}"""),
            (HttpStatusCode.OK, """{"data":[{"id":"whk_dois","url":"https://exemplo.invalid/webhook","enabled":true,"interrupted":false}],"hasMore":false}"""));
        using (var http = AsaasSandboxDiagnostics.CreateClient(mock5))
            if (await AsaasSandboxDiagnostics.CheckWebhooksAsync(http,valid,true,null,CancellationToken.None) ||
                mock5.Requests != 2 || mock5.Routes[1] != "/v3/webhooks?limit=100&offset=1") return false;
        Console.WriteLine("PASS: paginacao e ativo na segunda pagina"); passed++;

        var mock6 = new FakeHandler((HttpStatusCode.Redirect, """{"data":[],"hasMore":false}"""));
        using (var http = AsaasSandboxDiagnostics.CreateClient(mock6))
        {
            try { await AsaasSandboxDiagnostics.CheckWebhooksAsync(http,valid,true,null,CancellationToken.None); return false; }
            catch (InvalidOperationException) { }
        }
        Console.WriteLine("PASS: redirecionamento HTTP recusado"); passed++;

        Console.WriteLine($"PASS: {passed}/21 diagnosticos C# offline; sem rede real.");
        return passed == 21;
    }
}
