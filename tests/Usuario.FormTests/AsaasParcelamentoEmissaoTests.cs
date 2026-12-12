using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;

internal static class AsaasParcelamentoEmissaoTests
{
    private static int _aprovados;
    private static void Check(bool condicao, string descricao)
    {
        if (!condicao) throw new InvalidOperationException("FAIL: " + descricao);
        _aprovados++;
        Console.WriteLine("PASS: " + descricao);
    }

    private static void DeveFalhar(Action action, string descricao)
    {
        try { action(); }
        catch (Exception erro) when (erro is ArgumentException or InvalidOperationException)
        {
            Check(true, descricao);
            return;
        }
        throw new InvalidOperationException("FAIL: " + descricao);
    }

    private static IConfiguration Config(params (string chave, string valor)[] extras)
    {
        var valores = new Dictionary<string, string?>
        {
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:Enabled"] = "true",
            ["Asaas:SandboxWritesEnabled"] = "true",
            ["Asaas:SandboxCheckoutEnabled"] = "true",
            ["Asaas:Parcelamento:Enabled"] = "true",
            ["Asaas:Parcelamento:EmissaoSandboxEnabled"] = "true",
            ["Asaas:ApiKey"] = "$aact_hmlg_mock-sem-valor-real"
        };
        foreach (var (chave, valor) in extras) valores[chave] = valor;
        return new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
    }

    public static void Run()
    {
        var id = "pvh-" + Guid.NewGuid().ToString("N");
        var vencimento = DateTime.UtcNow.Date.AddDays(7);
        var config = Config();
        var proposta = AsaasParcelamentoEmissaoPolicy.Preparar(
            100m, 3, "CREDIT_CARD", "cus_123", vencimento, id, config);
        Check(proposta.TotalValue == 100m && proposta.InstallmentCount == 3 &&
            proposta.ExternalReference == id, "Total e referencia originados no backend.");
        using var documento = JsonDocument.Parse(proposta.JsonOficial());
        var corpo = documento.RootElement;
        Check(corpo.GetProperty("installmentCount").GetInt32() == 3 &&
            corpo.GetProperty("totalValue").GetDecimal() == 100m &&
            !corpo.TryGetProperty("value", out _) &&
            !corpo.TryGetProperty("installmentValue", out _),
            "Payload parcelado usa installmentCount e totalValue sem value avulso.");
        Check(!corpo.TryGetProperty("creditCard", out _) &&
            !corpo.TryGetProperty("creditCardHolderInfo", out _) &&
            !corpo.TryGetProperty("creditCardToken", out _),
            "Nenhuma informacao confidencial de cartao entra no payload.");
        Check(proposta.DueDate == vencimento.ToString("yyyy-MM-dd") &&
            proposta.BillingType == "CREDIT_CARD", "Vencimento e modalidade consistentes.");
        var comJuros = AsaasParcelamentoEmissaoPolicy.Preparar(100m, 2,
            "CREDIT_CARD", "cus_123", vencimento, id,
            Config(("Asaas:Parcelamento:MaximoParcelas", "2"),
                ("Asaas:Parcelamento:ModoJuros", "ComJuros"),
                ("Asaas:Parcelamento:JurosPercentuais:2", "5")));
        Check(comJuros.TotalValue == 105m, "Total final usa taxa comercial configurada.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(100m, 1,
            "CREDIT_CARD", "cus_123", vencimento, id, config), "Uma parcela usa payload avulso separado.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(100m, 13,
            "CREDIT_CARD", "cus_123", vencimento, id, config), "Quantidade acima de 12 bloqueada.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(10m, 10,
            "CREDIT_CARD", "cus_123", vencimento, id, config), "Parcelas abaixo do valor minimo rejeitadas.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(100m, 3,
            "BOLETO", "cus_123", vencimento, id, config), "Checkout parcelado restringe modalidade.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(100m, 3,
            "CREDIT_CARD", "cus_123", vencimento, "ref-invalida", config), "Referencia nao persistida recusada.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(100m, 3,
            "CREDIT_CARD", "cus_123", vencimento, id,
            Config(("Asaas:Environment", "Production"))), "Production permanece bloqueada.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(100m, 3,
            "CREDIT_CARD", "cus_123", vencimento, id,
            Config(("Asaas:Parcelamento:EmissaoSandboxEnabled", "false"))),
            "Emissao parcelada sem opt-in permanece bloqueada.");
        DeveFalhar(() => AsaasParcelamentoEmissaoPolicy.Preparar(100m, 3,
            "CREDIT_CARD", "cus_123", vencimento, id,
            Config(("Asaas:SandboxWritesEnabled", "false"))),
            "Escrita Sandbox desligada bloqueia emissao.");
        Console.WriteLine($"Asaas parcela payload: {_aprovados} verificacoes.");
    }
}
