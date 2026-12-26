using System.Text.Json;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;

internal static class AsaasCobrancaAvulsaPayloadTests
{
    public static void Run()
    {
        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }

        static void Reject<T>(Action action, string label) where T : Exception
        {
            try { action(); throw new Exception("FAIL: " + label); }
            catch (T) { Console.WriteLine("PASS: " + label); }
        }

        var id = Guid.NewGuid();
        var cliente = AsaasClienteVinculo.CriarParaAmbiente("Production", null, id);
        cliente.VincularCliente("cus_synthetic");
        AsaasCobrancaVinculo Criar(string meio, string ambiente = "Production") =>
            AsaasCobrancaVinculo.CriarParaAmbiente(ambiente, id, null, id, 12.34m,
                new DateTime(2027, 1, 15), meio);
        foreach (var meio in new[] { "PIX", "BOLETO", "CREDIT_CARD" })
        {
            var payload = AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(Criar(meio), cliente);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(payload));
            var json = doc.RootElement;
            Check(json.EnumerateObject().Count() == 5 &&
                json.GetProperty("customer").GetString() == "cus_synthetic" &&
                json.GetProperty("billingType").GetString() == meio &&
                json.GetProperty("value").GetDecimal() == 12.34m &&
                json.GetProperty("dueDate").GetString() == "2027-01-15" &&
                json.GetProperty("externalReference").GetString() == "pvh-" + id.ToString("N"),
                "Contrato Production avulso " + meio + " sem dados de cartao");
        }
        // Mensalidade precisa de identidade do responsavel resolvida na origem persistida.
        // Um cliente Production qualquer nao prova titularidade do contrato.
        var beneficiarioId = Guid.NewGuid();
        var mensalidade = AsaasCobrancaVinculo.CriarParaAmbiente("Production", Guid.NewGuid(),
            Guid.NewGuid(), null, 12.34m, new DateTime(2027, 1, 15), "PIX");
        var clienteMensalidade = AsaasClienteVinculo.CriarParaAmbiente("Production", beneficiarioId, null);
        clienteMensalidade.VincularCliente("cus_mensalidade");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(
            mensalidade, clienteMensalidade), "Mensalidade sem titular confirmado recusa emissao");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(
            mensalidade, clienteMensalidade, Guid.NewGuid()), "Titular divergente recusa emissao");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(
            mensalidade, clienteMensalidade, Guid.Empty), "Titular vazio recusa emissao");
        Check(AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(
            mensalidade, clienteMensalidade, beneficiarioId).Customer == "cus_mensalidade",
            "Titular confirmado permite somente preparar payload");
        var sandbox = Criar("PIX", "Sandbox");
        Check(AsaasCobrancaAvulsaPayloadPolicy.PrepararSandbox(sandbox, "cus_synthetic").ExternalReference ==
            "pvh-" + id.ToString("N"), "Sandbox preserva contrato e referencia");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(sandbox, cliente),
            "Reserva Sandbox nao gera payload Production");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararSandbox(Criar("PIX"), "cus_synthetic"),
            "Reserva Production nao gera payload Sandbox");
        var clienteSandbox = AsaasClienteVinculo.CriarParaAmbiente("Sandbox", null, id);
        clienteSandbox.VincularCliente("cus_sandbox");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(Criar("PIX"), clienteSandbox),
            "Cliente Sandbox nao gera payload Production");
        var clienteOutro = AsaasClienteVinculo.CriarParaAmbiente("Production", null, Guid.NewGuid());
        clienteOutro.VincularCliente("cus_other");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(Criar("PIX"), clienteOutro),
            "Adesao divergente nao gera payload");
        var semVinculo = AsaasClienteVinculo.CriarParaAmbiente("Production", null, id);
        Reject<ArgumentException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(Criar("PIX"), semVinculo),
            "Cliente sem vinculo remoto recusado");
        var incerta = Criar("PIX");
        incerta.MarcarResultadoIncerto();
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(incerta, cliente),
            "Resultado incerto nao pode gerar nova emissao");
        var criada = Criar("PIX");
        criada.VincularCobranca("pay_synthetic");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(criada, cliente),
            "Cobranca ja vinculada nao pode gerar nova emissao");
        var parcelada = Criar("CREDIT_CARD");
        parcelada.ConfigurarParcelamento(2, 12.34m, 13m, "synthetic");
        Reject<InvalidOperationException>(() => AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(parcelada, cliente),
            "Reserva parcelada bloqueada no fluxo avulso");
    }
}
