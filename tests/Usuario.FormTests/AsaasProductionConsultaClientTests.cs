using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;

internal static class AsaasProductionConsultaClientTests
{
    private const string Key = "$aact_prod_fake_not_a_secret";
    private const string Reference = "pvh-b57f7c31018e4a119bcfd9032f9f1ec1";
    private const string Account = """
        {"id":"account_synthetic","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}
        """;
    private static readonly string Payment = """
        {"id":"pay_synthetic","externalReference":"REFERENCE","customer":"cus_synthetic","billingType":"PIX","value":12.34,"deleted":false,"status":"RECEIVED"}
        """.Replace("REFERENCE", Reference, StringComparison.Ordinal);

    private sealed class FakeHandler(string account, string payment,
        HttpStatusCode firstStatus = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var expect = ++Calls == 1 ? "myAccount/status/" : "payments/pay_synthetic";
            if (Calls > 2 || request.Method != HttpMethod.Get || request.Content is not null ||
                request.RequestUri?.AbsoluteUri != "https://api.asaas.com/v3/" + expect ||
                !request.Headers.TryGetValues("access_token", out var keys) || keys.Single() != Key)
                throw new Exception("FAIL: unexpected request");
            return Task.FromResult(new HttpResponseMessage(Calls == 1 ? firstStatus : HttpStatusCode.OK)
            {
                Content = new StringContent(Calls == 1 ? account : payment, Encoding.UTF8, "application/json")
            });
        }
    }

    private static Dictionary<string,string?> Values() => new()
    {
        ["Asaas:Environment"] = "Production",
        ["Asaas:Enabled"] = "false",
        ["Asaas:Production:ReadOnlyProbeEnabled"] = "true",
        ["Asaas:Production:ApiKey"] = Key,
        ["Asaas:Production:RemoteAccountId"] = "account_synthetic",
        ["Asaas:DatabaseIdentity"] = "b57f7c31-018e-4a11-9bcf-d9032f9f1ec1",
        ["Asaas:Production:AccountIdentity"] = "d1c6c8f3-a645-4d49-8260-92024dd60619",
        ["Asaas:SandboxWritesEnabled"] = "false",
        ["Asaas:SandboxCheckoutEnabled"] = "false",
        ["Asaas:SandboxPublicCheckoutEnabled"] = "false",
        ["Asaas:SandboxMensalidadeCheckoutEnabled"] = "false",
        ["Asaas:SandboxSegundaViaBeneficiarioEnabled"] = "false",
        ["Asaas:SandboxWebhooksEnabled"] = "false",
        ["Asaas:SandboxFinancialPostingEnabled"] = "false",
        ["Asaas:SandboxWorkerEnabled"] = "false",
        ["Asaas:SandboxReadProbeEnabled"] = "false"
    };

    public static async Task RunAsync()
    {
        async Task Check(string label, bool pass, int calls, string? account = null, string? payment = null,
            Action<Dictionary<string,string?>>? modify = null, string ambienteCobranca = "Production",
            string ambienteCliente = "Production", bool clienteDivergente = false, bool naoVinculada = false,
            HttpStatusCode code = HttpStatusCode.OK, bool mensalidade = false,
            bool titularConfirmado = false)
        {
            var values = Values();
            modify?.Invoke(values);
            using var handler = new FakeHandler(account ?? Account, payment ?? Payment, code);
            using var http = new HttpClient(handler);
            var client = new AsaasProductionConsultaClient(http,
                new ConfigurationBuilder().AddInMemoryCollection(values).Build());
            bool result;
            try
            {
                var solicitacao = Guid.ParseExact(Reference[4..], "N");
                var titular = Guid.NewGuid();
                var cobranca = AsaasCobrancaVinculo.CriarParaAmbiente(ambienteCobranca, solicitacao,
                    mensalidade ? Guid.NewGuid() : null, mensalidade ? null : solicitacao, 12.34m, new DateTime(2027, 1, 15), "PIX");
                var responsavel = AsaasClienteVinculo.CriarParaAmbiente(ambienteCliente,
                    mensalidade ? (clienteDivergente ? Guid.NewGuid() : titular) : null,
                    mensalidade ? null : (clienteDivergente ? Guid.NewGuid() : solicitacao));
                if (!naoVinculada) cobranca.VincularCobranca("pay_synthetic");
                responsavel.VincularCliente("cus_synthetic");
                var observation = await client.ConsultarAsync(cobranca, responsavel, CancellationToken.None,
                    titularConfirmado ? titular : null);
                result = observation.Status == "RECEIVED";
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or System.Text.Json.JsonException or HttpRequestException)
            {
                result = false;
            }
            if (result != pass || handler.Calls != calls) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }

        await Check("Production somente GET: conta e cobranca correspondentes", true, 2);
        await Check("Probe Production recusado em Sandbox", false, 0, modify: v => v["Asaas:Environment"] = "Sandbox");
        await Check("Production operacional continua bloqueada", false, 0, modify: v => v["Asaas:Enabled"] = "true");
        await Check("Sem opt-in le zero vezes", false, 0, modify: v => v["Asaas:Production:ReadOnlyProbeEnabled"] = "false");
        await Check("Chave Sandbox no slot Production rejeitada", false, 0, modify: v => v["Asaas:Production:ApiKey"] = "$aact_hmlg_fake");
        await Check("Slot Sandbox em Production rejeitado", false, 0, modify: v => v["Asaas:Sandbox:ApiKey"] = "$aact_hmlg_fake");
        await Check("Flag Sandbox indisponivel", false, 0, modify: v => v.Remove("Asaas:SandboxWorkerEnabled"));
        await Check("Flag Sandbox ativa recusada", false, 0, modify: v => v["Asaas:SandboxWorkerEnabled"] = "true");
        await Check("Flag global ausente recusada", false, 0, modify: v => v.Remove("Asaas:Enabled"));
        await Check("Marcadores internos iguais recusados", false, 0, modify: v => v["Asaas:Production:AccountIdentity"] = v["Asaas:DatabaseIdentity"]);
        await Check("Cobranca Sandbox nao pode consultar Production", false, 0, ambienteCobranca: "Sandbox");
        await Check("Cliente Sandbox nao pode consultar Production", false, 0, ambienteCliente: "Sandbox");
        await Check("Adesao de outra origem bloqueada", false, 0, clienteDivergente: true);
        await Check("Mensalidade sem titular confirmado bloqueada antes de GET", false, 0, mensalidade: true);
        await Check("Mensalidade de outro titular bloqueada antes de GET", false, 0, mensalidade: true,
            clienteDivergente: true, titularConfirmado: true);
        await Check("Mensalidade de titular confirmado consulta somente GET", true, 2, mensalidade: true,
            titularConfirmado: true);
        await Check("Reserva nao vinculada bloqueada", false, 0, naoVinculada: true);
        await Check("Identidade de conta incorreta bloqueia segunda consulta", false, 1, account: Account.Replace("account_synthetic", "other"));
        await Check("Conta pendente bloqueia segunda consulta", false, 1, account: Account.Replace("APPROVED", "PENDING"));
        await Check("Identidade JSON ambigua bloqueada", false, 1, account: Account.Replace("{", "{\"id\":\"other\","));
        await Check("Redirect nao aceito", false, 1, code: HttpStatusCode.Redirect);
        await Check("Resposta excessiva recusada", false, 1, account: new string('x', 66000));
        await Check("Pagamento de outro cliente recusado", false, 2, payment: Payment.Replace("cus_synthetic", "cus_other"));
        await Check("Pagamento com outra referencia recusado", false, 2, payment: Payment.Replace(Reference, "pvh-other"));
        await Check("Valor divergente recusado", false, 2, payment: Payment.Replace("12.34", "12.35"));
        await Check("Meio divergente recusado", false, 2, payment: Payment.Replace("PIX", "BOLETO"));
        await Check("Registro excluido recusado", false, 2, payment: Payment.Replace("false", "true"));
        await Check("Registro ambiguo recusado", false, 2, payment: Payment.Replace("{", "{\"id\":\"pay_other\","));
        await Check("Status ausente recusado", false, 2, payment: Payment.Replace("\"RECEIVED\"", "null"));
    }
}
