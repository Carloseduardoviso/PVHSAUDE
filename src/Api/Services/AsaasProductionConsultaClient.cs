using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Observacao de conciliacao somente leitura, sem permissao de baixa ou cobranca.</summary>
public sealed record AsaasProductionPaymentObservation(string Status);

/// <summary>
/// Cliente Production de diagnostico: valida a identidade remota antes de consultar uma
/// cobranca determinada. Nao registra clientes, emite pagamentos, entrega carteirinha,
/// altera banco ou concede autorizacao financeira.
/// </summary>
public sealed class AsaasProductionConsultaClient(HttpClient http, IConfiguration config)
{
    private const int MaxResponseBytes = 65536;
    private static readonly string[] SandboxFlags =
    [
        "SandboxWritesEnabled", "SandboxCheckoutEnabled", "SandboxPublicCheckoutEnabled",
        "SandboxMensalidadeCheckoutEnabled", "SandboxSegundaViaBeneficiarioEnabled",
        "SandboxWebhooksEnabled", "SandboxFinancialPostingEnabled", "SandboxWorkerEnabled",
        "SandboxReadProbeEnabled"
    ];

    private static bool Identificador(string? value, int max) =>
        value is { Length: > 0 } && value.Length <= max &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static bool FalseExplicitamente(string? value) =>
        bool.TryParse(value, out var flag) && !flag;

    private (string Key, string Account) ExigirConfiguracao()
    {
        AsaasEnvironmentPolicy.Validate(config);
        var key = config["Asaas:Production:ApiKey"];
        var account = config["Asaas:Production:RemoteAccountId"];
        if (config["Asaas:Environment"] != AsaasEnvironmentPolicy.Production ||
            !FalseExplicitamente(config["Asaas:Enabled"]) ||
            !config.GetValue<bool>("Asaas:Production:ReadOnlyProbeEnabled") ||
            !string.IsNullOrEmpty(config["Asaas:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:Sandbox:ApiKey"]) ||
            SandboxFlags.Any(flag => !FalseExplicitamente(config["Asaas:" + flag])) ||
            key is null || !key.StartsWith("$aact_prod_", StringComparison.Ordinal) ||
            key.Length <= "$aact_prod_".Length ||
            key.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '$' or '_' or '-')) ||
            !Identificador(account, 150) ||
            !Guid.TryParse(config["Asaas:DatabaseIdentity"], out var database) || database == Guid.Empty ||
            !Guid.TryParse(config["Asaas:Production:AccountIdentity"], out var identity) ||
            identity == Guid.Empty || identity == database)
            throw new InvalidOperationException("Diagnostico Production desabilitado ou configuracao segregada incompleta.");

        return (key, account!);
    }

    private static void ExigirObjetoSemDuplicatas(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new JsonException("Resposta Asaas invalida.");
        var nomes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var propriedade in element.EnumerateObject())
            if (!nomes.Add(propriedade.Name))
                throw new JsonException("Resposta Asaas ambigua.");
    }

    private static string Texto(JsonElement element, string nome)
    {
        if (!element.TryGetProperty(nome, out var value) ||
            value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new JsonException("Resposta Asaas incompleta.");
        return value.GetString()!;
    }

    private async Task<JsonDocument> GetAsync(string rota, string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            AsaasApiRequestPolicy.CriarUri(AsaasEnvironmentPolicy.Production, rota));
        request.Headers.Add("access_token", key);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PVHSAUDE", "1.0"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK ||
            response.Content.Headers.ContentLength is > MaxResponseBytes)
            throw new InvalidOperationException("Consulta Production inconclusiva.");
        await response.Content.LoadIntoBufferAsync(MaxResponseBytes, ct);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct),
            new JsonDocumentOptions { MaxDepth = 32 });
    }

    /// <summary>
    /// Confere IDs, referencia, valor, meio e exclusao contra a expectativa local.
    /// Resultado consultivo: nao prova marcador SQL nem substitui conciliacao transacional.
    /// </summary>
    public async Task<AsaasProductionPaymentObservation> ConsultarAsync(
        AsaasCobrancaVinculo cobranca, AsaasClienteVinculo cliente, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        ArgumentNullException.ThrowIfNull(cliente);
        cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        cliente.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if (cobranca.Estado != "Criada" ||
            (cobranca.IntencaoVendaId.HasValue && cobranca.IntencaoVendaId != cliente.IntencaoVendaId) ||
            (cobranca.MensalidadeId.HasValue && !cliente.BeneficiarioId.HasValue))
            throw new InvalidOperationException("Vinculos Production invalidos ou nao reconciliados.");

        var pagamentoId = cobranca.CobrancaAsaasId;
        var referencia = cobranca.ReferenciaExterna;
        var clienteId = cliente.ClienteAsaasId;
        var valor = cobranca.Valor;
        var meio = cobranca.Meio;
        if (!Identificador(pagamentoId, 100) || !pagamentoId!.StartsWith("pay_", StringComparison.Ordinal) ||
            pagamentoId!.Length <= 4 || !Identificador(clienteId, 100) ||
            !clienteId!.StartsWith("cus_", StringComparison.Ordinal) || clienteId!.Length <= 4 ||
            referencia is not { Length: 36 } || !referencia.StartsWith("pvh-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(referencia[4..], "N", out var vinculo) || vinculo == Guid.Empty ||
            valor <= 0 || decimal.Round(valor, 2) != valor || meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Expectativa de cobranca invalida.");

        var (key, account) = ExigirConfiguracao();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var identidade = await GetAsync("myAccount/status/", key, timeout.Token);
        var a = identidade.RootElement;
        ExigirObjetoSemDuplicatas(a);
        if (Texto(a, "id") != account ||
            new[] { "commercialInfo", "bankAccountInfo", "documentation", "general" }
                .Any(field => Texto(a, field) != "APPROVED"))
            throw new InvalidOperationException("Identidade ou aprovacao da conta Production nao confirmada.");

        // Nenhum POST, retry automatico, fallback de ambiente ou URL definida pelo chamador.
        using var pagamento = await GetAsync("payments/" + pagamentoId, key, timeout.Token);
        var p = pagamento.RootElement;
        ExigirObjetoSemDuplicatas(p);
        if (Texto(p, "id") != pagamentoId || Texto(p, "externalReference") != referencia ||
            Texto(p, "customer") != clienteId || Texto(p, "billingType") != meio ||
            !p.TryGetProperty("value", out var quantia) || quantia.ValueKind != JsonValueKind.Number ||
            !quantia.TryGetDecimal(out var recebido) || recebido != valor ||
            !p.TryGetProperty("deleted", out var deleted) || deleted.ValueKind != JsonValueKind.False)
            throw new InvalidOperationException("Cobranca Production nao corresponde a expectativa local.");

        var status = Texto(p, "status");
        if (!Identificador(status, 64))
            throw new JsonException("Status Asaas invalido.");
        return new AsaasProductionPaymentObservation(status);
    }
}
