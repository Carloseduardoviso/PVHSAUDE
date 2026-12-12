using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Contrato imutavel de preparacao de uma cobranca parcelada no Asaas Sandbox.
/// Nao efetua HTTP, nao salva no banco e nao habilita a emissao.
/// </summary>
public sealed record AsaasParcelamentoEmissao(
    string Customer, string BillingType, int InstallmentCount, decimal TotalValue,
    string DueDate, string ExternalReference)
{
    public string JsonOficial() => JsonSerializer.Serialize(new
    {
        customer = Customer,
        billingType = BillingType,
        installmentCount = InstallmentCount,
        totalValue = TotalValue,
        dueDate = DueDate,
        externalReference = ExternalReference
    });
}

public static class AsaasParcelamentoEmissaoPolicy
{
    /// <summary>
    /// A emissao real requer uma segunda flag, independente da simulacao.
    /// Nenhum endpoint nem worker chama esta politica na fase atual.
    /// </summary>
    public static bool EscritaLiberada(IConfiguration config) =>
        AsaasParcelamentoPolicy.Habilitado(config) &&
        config.GetValue<bool>("Asaas:Enabled") &&
        config.GetValue<bool>("Asaas:SandboxWritesEnabled") &&
        config.GetValue<bool>("Asaas:SandboxCheckoutEnabled") &&
        config.GetValue<bool>("Asaas:Parcelamento:EmissaoSandboxEnabled") &&
        AsaasApiRequestPolicy.TemChaveSandbox(config);

    public static AsaasParcelamentoEmissao Preparar(
        decimal valorBaseDoBanco, int quantidade, string meio, string clienteId,
        DateTime vencimento, string referenciaPersistida, IConfiguration config)
    {
        if (!EscritaLiberada(config))
            throw new InvalidOperationException("Emissao parcelada Sandbox nao autorizada.");
        if (meio != "CREDIT_CARD")
            throw new ArgumentException("Parcelamento deste checkout exige CREDIT_CARD.", nameof(meio));
        if (quantidade < 2 || quantidade > AsaasParcelamentoPolicy.MaximoSeguroInicial)
            throw new ArgumentOutOfRangeException(nameof(quantidade), "Parcelamento exige de 2 a 12 parcelas.");
        if (string.IsNullOrWhiteSpace(clienteId) || clienteId.Length > 100 ||
            !clienteId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Cliente Asaas invalido.", nameof(clienteId));
        if (referenciaPersistida is null || referenciaPersistida.Length != 36 ||
            !referenciaPersistida.StartsWith("pvh-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(referenciaPersistida[4..], "N", out var origem) ||
            origem == Guid.Empty)
            throw new ArgumentException("Referencia persistida invalida.", nameof(referenciaPersistida));
        if (vencimento.Date < DateTime.UtcNow.Date || vencimento.Date > DateTime.UtcNow.Date.AddDays(30))
            throw new ArgumentOutOfRangeException(nameof(vencimento), "Vencimento fora da janela Sandbox.");
        var opcao = AsaasParcelamentoPolicy.Simular(valorBaseDoBanco, config)
            .SingleOrDefault(x => x.Quantidade == quantidade)
            ?? throw new InvalidOperationException("Numero de parcelas nao permitido para o valor do plano.");
        if (opcao.ValorTotal <= 0 || opcao.ValorTotal != decimal.Round(opcao.ValorTotal, 2))
            throw new InvalidOperationException("Total parcelado invalido.");
        return new AsaasParcelamentoEmissao(clienteId, meio, quantidade, opcao.ValorTotal,
            vencimento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), referenciaPersistida);
    }
}
