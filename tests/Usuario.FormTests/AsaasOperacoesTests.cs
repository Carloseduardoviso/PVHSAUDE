using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;

internal static class AsaasOperacoesTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject<T>(Func<Task> action, string label) where T : Exception
        {
            try { await action(); throw new Exception("FAIL: " + label); }
            catch (T) { Console.WriteLine("PASS: " + label); }
        }
        IConfiguration Config(bool on = true, bool writes = false, string env = "Sandbox", string key = "teste") =>
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = on.ToString(), ["Asaas:SandboxWritesEnabled"] = writes.ToString(),
                ["Asaas:Environment"] = env, ["Asaas:ApiKey"] = key
            }).Build();

        var handler = new Handler();
        using var http = new HttpClient(handler);
        var vinculo = Guid.NewGuid();
        var refCliente = "pvh-cliente-" + vinculo.ToString("N");
        var cobranca = new AsaasCobrancaVinculo(Guid.NewGuid(), Guid.NewGuid(), null, 89.90m,
            new DateTime(2027, 2, 15), "PIX");
        var referencia = cobranca.ReferenciaExterna;

        await Reject<InvalidOperationException>(async () =>
            _ = await new AsaasSandboxOperacoesClient(http, Config(on: false)).BuscarClienteAsync(vinculo, default),
            "Operacoes Asaas desligadas bloqueiam leitura");
        await Reject<InvalidOperationException>(async () =>
            _ = await new AsaasSandboxOperacoesClient(http, Config(env: "Production", writes: true))
                .CriarCobrancaAsync(cobranca, "cus_teste", default),
            "Operacoes Asaas nunca escrevem em producao");
        await Reject<InvalidOperationException>(async () =>
            _ = await new AsaasSandboxOperacoesClient(http, Config(key: "")).BuscarClienteAsync(vinculo, default),
            "Operacoes exigem chave Sandbox");
        await Reject<InvalidOperationException>(async () =>
            _ = await new AsaasSandboxOperacoesClient(http, Config()).CriarCobrancaAsync(cobranca, "cus_teste", default),
            "Escrita exige opt-in independente");
        await Reject<ArgumentException>(async () =>
            _ = await new AsaasSandboxOperacoesClient(http, Config()).BuscarCobrancaAsync("../invalido", default),
            "Referencia de cobranca invalida nao gera HTTP");
        await Reject<ArgumentException>(async () =>
            _ = await new AsaasSandboxOperacoesClient(http, Config(writes: true))
                .CriarCobrancaAsync(cobranca, "pay_not_customer", default),
            "Identificador de pagamento nao pode ser enviado como cliente");
        Check(handler.Calls.Count == 0, "Bloqueios nao enviaram requisicoes externas");

        handler.Enqueue($$"""{"data":[{"id":"cus_teste","externalReference":"{{refCliente}}"}],"hasMore":false}""");
        var api = new AsaasSandboxOperacoesClient(http, Config(writes: true));
        var cliente = await api.BuscarClienteAsync(vinculo, default);
        Check(cliente?.Id == "cus_teste", "Cliente localizado pelo identificador persistido");
        Check(handler.Calls[^1].Method == "GET" &&
              handler.Calls[^1].Url.Contains("/v3/customers?externalReference=" + refCliente) &&
              handler.Calls[^1].Token == "teste", "Busca de cliente usa URL e credencial Sandbox");
        var configChaveNova = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "true",
                ["Asaas:Environment"] = "Sandbox",
                ["Asaas:Sandbox:ApiKey"] = "$aact_hmlg_mock_slot_separado"
            }).Build();
        handler.Enqueue($$"""{"data":[{"id":"cus_teste","externalReference":"{{refCliente}}"}],"hasMore":false}""");
        var clienteNovaChave = await new AsaasSandboxOperacoesClient(http, configChaveNova)
            .BuscarClienteAsync(vinculo, default);
        Check(clienteNovaChave?.Id == "cus_teste" &&
              handler.Calls[^1].Token == "$aact_hmlg_mock_slot_separado" &&
              handler.Calls[^1].Url.StartsWith("https://api-sandbox.asaas.com/v3/", StringComparison.Ordinal),
            "Novo slot Sandbox autentica GET no host oficial sem credencial legada");


        handler.Enqueue($$"""{"data":[{"id":"pay_teste","externalReference":"{{referencia}}","status":"PENDING","invoiceUrl":"https://sandbox.asaas.com/i/teste"}],"hasMore":false}""");
        var encontrada = await api.BuscarCobrancaAsync(referencia, default);
        Check(encontrada?.Id == "pay_teste" && encontrada.Status == "PENDING",
            "Reconciliacao encontra cobranca sem registrar pagamento");

        handler.Enqueue($$"""{"id":"cus_teste","externalReference":"{{refCliente}}"}""");
        var criada = await api.CriarClienteAsync(vinculo, "Pagador Teste", "52998224725", default);
        using var customerJson = JsonDocument.Parse(handler.Calls[^1].Body!);
        Check(criada.Id == "cus_teste" && handler.Calls[^1].Method == "POST" &&
              customerJson.RootElement.GetProperty("name").GetString() == "Pagador Teste" &&
              customerJson.RootElement.GetProperty("externalReference").GetString() == refCliente,
            "Criacao Sandbox envia cliente e referencia estavel");

        handler.Enqueue($$"""{"id":"pay_teste","externalReference":"{{referencia}}","status":"PENDING"}""");
        var resultado = await api.CriarCobrancaAsync(cobranca, "cus_teste", default);
        using var paymentJson = JsonDocument.Parse(handler.Calls[^1].Body!);
        Check(resultado.Id == "pay_teste" && handler.Calls[^1].Url.EndsWith("/v3/payments") &&
              paymentJson.RootElement.GetProperty("customer").GetString() == "cus_teste" &&
              paymentJson.RootElement.GetProperty("billingType").GetString() == "PIX" &&
              paymentJson.RootElement.GetProperty("value").GetDecimal() == 89.90m &&
              paymentJson.RootElement.GetProperty("dueDate").GetString() == "2027-02-15" &&
              paymentJson.RootElement.GetProperty("externalReference").GetString() == referencia,
            "Criacao Sandbox preserva valor, vencimento e referencia");

        cobranca.MarcarResultadoIncerto();
        var total = handler.Calls.Count;
        await Reject<InvalidOperationException>(async () =>
            _ = await api.CriarCobrancaAsync(cobranca, "cus_teste", default),
            "Resultado incerto nunca executa POST outra vez");
        Check(handler.Calls.Count == total, "Sem retry sobre cobranca inconclusiva");

        var falhaRede = new AsaasCobrancaVinculo(Guid.NewGuid(), Guid.NewGuid(), null, 39.90m,
            new DateTime(2027, 2, 20), "BOLETO");
        handler.FailNext = true;
        var antesFalha = handler.Calls.Count;
        await Reject<HttpRequestException>(async () =>
            _ = await api.CriarCobrancaAsync(falhaRede, "cus_teste", default),
            "Falha de rede e tratada como resultado inconclusivo");
        Check(handler.Calls.Count == antesFalha + 1, "Falha de rede nao causa retry automatico");
        falhaRede.MarcarResultadoIncerto();
        await Reject<InvalidOperationException>(async () =>
            _ = await api.CriarCobrancaAsync(falhaRede, "cus_teste", default),
            "Cobranca inconclusiva exige conciliacao antes de repetir");
        Check(handler.Calls.Count == antesFalha + 1, "Protecao apos timeout evita nova chamada externa");

        handler.Enqueue($$"""{"data":[{"id":"pay_a","externalReference":"{{referencia}}","status":"PENDING"},{"id":"pay_b","externalReference":"{{referencia}}","status":"PENDING"}],"hasMore":false}""");
        await Reject<InvalidOperationException>(async () =>
            _ = await api.BuscarCobrancaAsync(referencia, default),
            "Duplicidade remota requer intervencao em vez de escolha arbitraria");

        handler.Enqueue($$"""{"data":[],"hasMore":false}""");
        Check(await api.BuscarCobrancaAsync(referencia, default) is null,
            "Consulta sem cobranca nao equivale a comprovante de pagamento");
    }

    private sealed record Call(string Method, string Url, string Token, string? Body);
    private sealed class Handler : HttpMessageHandler
    {
        private readonly Queue<string> _respostas = new();
        public List<Call> Calls { get; } = [];
        public bool FailNext { get; set; }
        public void Enqueue(string json) => _respostas.Enqueue(json);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add(new Call(request.Method.Method, request.RequestUri!.ToString(),
                request.Headers.GetValues("access_token").Single(),
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            if (FailNext)
            {
                FailNext = false;
                throw new HttpRequestException("Falha simulada da rede Sandbox.");
            }
            if (!_respostas.TryDequeue(out var response))
                throw new InvalidOperationException("Requisicao HTTP inesperada.");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json")
            };
        }
    }
}
