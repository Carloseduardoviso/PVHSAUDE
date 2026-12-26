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
        HttpStatusCode firstStatus = HttpStatusCode.OK, string expectedPaymentPath = "payments/pay_synthetic",
        HttpStatusCode paymentStatus = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var expect = ++Calls == 1 ? "myAccount/status/" : expectedPaymentPath;
            if (Calls > 2 || request.Method != HttpMethod.Get || request.Content is not null ||
                request.RequestUri?.AbsoluteUri != "https://api.asaas.com/v3/" + expect ||
                !request.Headers.TryGetValues("access_token", out var keys) || keys.Single() != Key)
                throw new Exception("FAIL: unexpected request");
            return Task.FromResult(new HttpResponseMessage(Calls == 1 ? firstStatus : paymentStatus)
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

        // Conciliação por referência observa um resultado incerto sem alterar o registro.
        static string Page(params string[] items) =>
            "{\"object\":\"list\",\"hasMore\":false,\"totalCount\":" + items.Length +
            ",\"limit\":2,\"offset\":0,\"data\":[" + string.Join(",", items) + "]}";
        var page = Page(Payment);
        var found = AsaasProductionReferenceOutcome.CorrespondenciaUnica;
        var absent = AsaasProductionReferenceOutcome.AusenciaInconclusiva;

        async Task CheckReference(string label, AsaasProductionReferenceOutcome? expected, int calls,
            string? response = null, string? account = null, string estado = "ReconciliacaoPendente",
            string ambienteCobranca = "Production", string ambienteCliente = "Production",
            bool mensalidade = false, bool titularConfirmado = false, bool clienteDivergente = false,
            Action<Dictionary<string, string?>>? modify = null, HttpStatusCode paymentStatus = HttpStatusCode.OK,
            string? clienteId = "cus_synthetic", string meio = "PIX", bool parcelada = false)
        {
            var values = Values();
            modify?.Invoke(values);
            using var handler = new FakeHandler(account ?? Account, response ?? page,
                expectedPaymentPath: "payments?externalReference=" + Reference + "&limit=2&offset=0",
                paymentStatus: paymentStatus);
            using var http = new HttpClient(handler);
            var client = new AsaasProductionConsultaClient(http,
                new ConfigurationBuilder().AddInMemoryCollection(values).Build());
            var solicitacao = Guid.ParseExact(Reference[4..], "N");
            var titular = Guid.NewGuid();
            var cobranca = AsaasCobrancaVinculo.CriarParaAmbiente(ambienteCobranca, solicitacao,
                mensalidade ? Guid.NewGuid() : null, mensalidade ? null : solicitacao,
                12.34m, new DateTime(2027, 1, 15), meio);
            if (parcelada) cobranca.ConfigurarParcelamento(2, 12.34m, 12.34m, "ficticia");
            if (estado == "ReconciliacaoPendente") cobranca.MarcarResultadoIncerto();
            if (estado == "Criada") cobranca.VincularCobranca("pay_already_bound");
            var responsavel = AsaasClienteVinculo.CriarParaAmbiente(ambienteCliente,
                mensalidade ? (clienteDivergente ? Guid.NewGuid() : titular) : null,
                mensalidade ? null : (clienteDivergente ? Guid.NewGuid() : solicitacao));
            if (clienteId is not null) responsavel.VincularCliente(clienteId);
            var originalEstado = cobranca.Estado;
            var originalId = cobranca.CobrancaAsaasId;
            var originalAtualizacao = cobranca.AtualizadoEmUtc;

            AsaasProductionReferenceObservation? result = null;
            var rejected = false;
            try
            {
                result = await client.BuscarResultadoIncertoAsync(cobranca, responsavel,
                    CancellationToken.None, titularConfirmado ? titular : null);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or
                System.Text.Json.JsonException or HttpRequestException)
            {
                rejected = true;
            }
            if (handler.Calls != calls || (expected is null ? !rejected : rejected) ||
                (expected is not null && result?.Resultado != expected) ||
                (expected == absent && (result?.PagamentoId is not null || result?.Status is not null)) ||
                (expected == found && (result?.PagamentoId != "pay_synthetic" ||
                    result.Status != (response?.Contains("\"PENDING\"", StringComparison.Ordinal) == true ? "PENDING" :
                        response?.Contains("\"REFUNDED\"", StringComparison.Ordinal) == true ? "REFUNDED" : "RECEIVED"))) ||
                cobranca.Estado != originalEstado || cobranca.CobrancaAsaasId != originalId ||
                cobranca.AtualizadoEmUtc != originalAtualizacao)
                throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }

        await CheckReference("Referencia unica observada sem atualizar reserva", found, 2);
        await CheckReference("Ausencia em listagem completa e inconclusiva, nao autoriza reenvio", absent, 2, response: Page());
        await CheckReference("Observacao PENDING nao constitui baixa", found, 2,
            response: Page(Payment.Replace("RECEIVED", "PENDING")));
        await CheckReference("Observacao REFUNDED nao constitui estorno", found, 2,
            response: Page(Payment.Replace("RECEIVED", "REFUNDED")));
        await CheckReference("Mensalidade de titular confirmado permite busca", found, 2,
            mensalidade: true, titularConfirmado: true);
        await CheckReference("Mensalidade sem titular confirmado bloqueia busca", null, 0, mensalidade: true);
        await CheckReference("Mensalidade de outro titular bloqueia busca", null, 0,
            mensalidade: true, titularConfirmado: true, clienteDivergente: true);
        await CheckReference("Adesao com cliente de outra origem bloqueada", null, 0, clienteDivergente: true);
        await CheckReference("Reserva Sandbox bloqueada na busca", null, 0, ambienteCobranca: "Sandbox");
        await CheckReference("Cliente Sandbox bloqueado na busca", null, 0, ambienteCliente: "Sandbox");
        await CheckReference("Cliente sem identificador remoto bloqueado", null, 0, clienteId: null);
        await CheckReference("Cliente com id invalido bloqueado", null, 0, clienteId: "pay_wrong_prefix");
        await CheckReference("Reserva Pendente nao representa tentativa incerta", null, 0, estado: "Pendente");
        await CheckReference("Reserva ja vinculada exige consulta por id", null, 0, estado: "Criada");
        await CheckReference("Busca avulsa nao aceita reserva de parcelamento", null, 0, meio: "CREDIT_CARD", parcelada: true);
        await CheckReference("Busca sem opt-in bloqueada", null, 0,
            modify: v => v["Asaas:Production:ReadOnlyProbeEnabled"] = "false");
        await CheckReference("Busca com Production ativa bloqueada", null, 0,
            modify: v => v["Asaas:Enabled"] = "true");
        await CheckReference("Busca valida conta antes da lista", null, 1,
            account: Account.Replace("account_synthetic", "account_other"));
        await CheckReference("Conta nao aprovada bloqueia busca", null, 1, account: Account.Replace("APPROVED", "PENDING"));
        await CheckReference("Resposta HTTP 404 nao prova ausencia", null, 2, paymentStatus: HttpStatusCode.NotFound);
        await CheckReference("Redirect nao prova ausencia", null, 2, paymentStatus: HttpStatusCode.Redirect);
        await CheckReference("Resultado duplicado rejeitado mesmo com mesmo id", null, 2, response: Page(Payment, Payment));
        await CheckReference("Dois pagamentos distintos para referencia rejeitados", null, 2,
            response: Page(Payment, Payment.Replace("pay_synthetic", "pay_other")));
        await CheckReference("Pagina com mais resultados rejeitada", null, 2,
            response: page.Replace("\"hasMore\":false", "\"hasMore\":true"));
        await CheckReference("Pagina vazia com mais resultados nunca prova ausencia", null, 2,
            response: Page().Replace("\"hasMore\":false", "\"hasMore\":true"));
        await CheckReference("Flag hasMore ausente rejeitada", null, 2, response: page.Replace("\"hasMore\":false,", ""));
        await CheckReference("Flag hasMore textual rejeitada", null, 2, response: page.Replace("\"hasMore\":false", "\"hasMore\":\"false\""));
        await CheckReference("Offset divergente rejeitado", null, 2, response: page.Replace("\"offset\":0", "\"offset\":1"));
        await CheckReference("Limite divergente rejeitado", null, 2, response: page.Replace("\"limit\":2", "\"limit\":1"));
        await CheckReference("Contagem divergente rejeitada", null, 2, response: page.Replace("\"totalCount\":1", "\"totalCount\":2"));
        await CheckReference("Contagem ausente rejeitada", null, 2, response: page.Replace("\"totalCount\":1,", ""));
        await CheckReference("Lista sem objeto list rejeitada", null, 2, response: page.Replace("\"object\":\"list\",", ""));
        await CheckReference("Lista com JSON ambiguo rejeitada", null, 2,
            response: page.Replace("{\"object\":", "{\"hasMore\":true,\"object\":"));
        await CheckReference("Pagamento com JSON ambiguo rejeitado", null, 2,
            response: Page(Payment.Replace("{", "{\"id\":\"pay_other\",")));
        await CheckReference("Identificador de pagamento invalido rejeitado", null, 2,
            response: Page(Payment.Replace("pay_synthetic", "cus_wrong")));
        await CheckReference("Referencia divergente rejeitada", null, 2, response: Page(Payment.Replace(Reference, "pvh-other")));
        await CheckReference("Cliente remoto divergente rejeitado", null, 2,
            response: Page(Payment.Replace("cus_synthetic", "cus_other")));
        await CheckReference("Valor divergente rejeitado", null, 2, response: Page(Payment.Replace("12.34", "12.35")));
        await CheckReference("Meio divergente rejeitado", null, 2, response: Page(Payment.Replace("PIX", "BOLETO")));
        await CheckReference("Pagamento removido rejeitado", null, 2, response: Page(Payment.Replace("false", "true")));
        await CheckReference("Marcador deleted ausente rejeitado", null, 2,
            response: Page(Payment.Replace("\"deleted\":false,", "")));
        await CheckReference("Status ausente rejeitado", null, 2, response: Page(Payment.Replace("\"status\":\"RECEIVED\"", "\"status\":null")));
        await CheckReference("Status remoto desconhecido rejeitado", null, 2, response: Page(Payment.Replace("RECEIVED", "UNKNOWN")));
        await CheckReference("Lista acima do limite de bytes rejeitada", null, 2, response: new string('x', 66000));
    }
}
