using System.Globalization;
using System.Text.Json.Serialization;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Contrato de emissao avulsa; cartao usa somente a fatura hospedada.</summary>
public sealed record AsaasCobrancaAvulsaPayload(
    [property: JsonPropertyName("customer")] string Customer,
    [property: JsonPropertyName("billingType")] string BillingType,
    [property: JsonPropertyName("value")] decimal Value,
    [property: JsonPropertyName("dueDate")] string DueDate,
    [property: JsonPropertyName("externalReference")] string ExternalReference);

/// <summary>
/// Prepara o mesmo contrato da API para Sandbox e Production, sem rede, SQL ou
/// autorizacao financeira. Uma nova emissao exige reserva transacional e gate externo.
/// </summary>
public static class AsaasCobrancaAvulsaPayloadPolicy
{
    public static AsaasCobrancaAvulsaPayload PrepararSandbox(AsaasCobrancaVinculo vinculo,
        string clienteAsaasId) => Preparar(vinculo, clienteAsaasId, AsaasEnvironmentPolicy.Sandbox);

    public static AsaasCobrancaAvulsaPayload PrepararProduction(AsaasCobrancaVinculo vinculo,
        AsaasClienteVinculo cliente, Guid? beneficiarioMensalidadeConfirmado = null)
    {
        ArgumentNullException.ThrowIfNull(vinculo);
        ArgumentNullException.ThrowIfNull(cliente);
        ExigirOrigemProduction(vinculo, cliente, beneficiarioMensalidadeConfirmado);
        return Preparar(vinculo, cliente.ClienteAsaasId, AsaasEnvironmentPolicy.Production);
    }

    // O responsavel de mensalidade deve ser resolvido pelo contrato persistido.
    // Sem esse vinculo explicito, nem a consulta nem a emissao sao autorizadas.
    internal static void ExigirOrigemProduction(AsaasCobrancaVinculo vinculo,
        AsaasClienteVinculo cliente, Guid? beneficiarioMensalidadeConfirmado)
    {
        vinculo.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        cliente.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        var adesao = vinculo.IntencaoVendaId;
        var mensalidade = vinculo.MensalidadeId;
        bool corresponde = adesao is Guid origem && origem != Guid.Empty && mensalidade is null &&
            cliente.IntencaoVendaId == origem && cliente.BeneficiarioId is null &&
            beneficiarioMensalidadeConfirmado is null;
        corresponde |= mensalidade is Guid parcela && parcela != Guid.Empty && adesao is null &&
            beneficiarioMensalidadeConfirmado is Guid titular && titular != Guid.Empty &&
            cliente.BeneficiarioId == titular && cliente.IntencaoVendaId is null;
        if (!corresponde)
            throw new InvalidOperationException("Responsavel Production nao corresponde a origem.");
    }

    private static AsaasCobrancaAvulsaPayload Preparar(AsaasCobrancaVinculo vinculo,
        string? clienteId, string ambiente)
    {
        ArgumentNullException.ThrowIfNull(vinculo);
        vinculo.ExigirAmbiente(ambiente);
        if (vinculo.SolicitacaoId == Guid.Empty ||
            vinculo.ReferenciaExterna != "pvh-" + vinculo.SolicitacaoId.ToString("N") ||
            vinculo.Valor <= 0 || decimal.Round(vinculo.Valor, 2) != vinculo.Valor ||
            vinculo.Vencimento == default || vinculo.Meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Intencao de cobranca invalida.", nameof(vinculo));
        if (vinculo.QuantidadeParcelas != 1 || vinculo.ParcelamentoAsaasId is not null ||
            vinculo.Estado != "Pendente" || vinculo.CobrancaAsaasId is not null)
            throw new InvalidOperationException("Reserva exige reconciliacao ou fluxo de parcelamento.");
        if (clienteId is null || clienteId.Length is <= 4 or > 100 ||
            !clienteId.StartsWith("cus_", StringComparison.Ordinal) ||
            !clienteId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Cliente Asaas invalido.", nameof(clienteId));

        return new AsaasCobrancaAvulsaPayload(clienteId, vinculo.Meio, vinculo.Valor,
            vinculo.Vencimento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), vinculo.ReferenciaExterna);
    }
}
