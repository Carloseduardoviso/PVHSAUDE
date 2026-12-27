using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>Ticket de capacidade interna emitido somente apos estado incerto persistido.
/// Consumo unico em memoria; reiniciar nao recria o ticket.</summary>
public sealed class AsaasProductionEmissaoEnsaioTicket
{
    private int consumido;
    internal AsaasProductionReferenceExpectation Expectativa { get; }
    internal AsaasCobrancaAvulsaPayload Payload { get; }
    internal bool Operacional { get; }
    internal AsaasProductionEmissaoEnsaioTicket(AsaasProductionReferenceExpectation expectativa,
        AsaasCobrancaAvulsaPayload payload, bool operacional = false)
    {
        Expectativa = expectativa;
        Payload = payload; Operacional=operacional;
    }

    internal void Consumir()
    {
        if (Interlocked.Exchange(ref consumido, 1) != 0)
            throw new InvalidOperationException("Ticket sintetico ja consumido; exige conciliacao.");
    }
}

/// <summary>Resposta tipada, sem baixa ou permissao financeira; URL apenas interna no modo operacional.</summary>
public sealed class AsaasProductionEmissaoObservation
{
    public string PagamentoId { get; }
    public string Status { get; }
    internal bool Operacional { get; }
    internal string? UrlHospedada { get; }
    internal AsaasProductionReferenceExpectation Expectativa { get; }
    internal AsaasProductionEmissaoObservation(AsaasProductionReferenceExpectation expectativa,
        string pagamentoId, string status, bool operacional=false, string? urlHospedada=null)
    {
        Expectativa = expectativa;
        PagamentoId = pagamentoId;
        Status = status; Operacional=operacional; UrlHospedada=urlHospedada;
    }
}

/// <summary>Contrato exclusivamente ficticio, sem host, credencial ou transporte HTTP.
/// Nao existe implementacao operacional nem registro de DI.</summary>
public interface IAsaasProductionEmissaoSimuladaTransport
{
    Task<ReadOnlyMemory<byte>> EmitirFicticioAsync(AsaasCobrancaAvulsaPayload payload, CancellationToken ct);
}

/// <summary>Valida resposta ficticia do contrato de emissao. Sem HttpClient, chamadas externas,
/// chaves, rota, worker ou permissao para criar pagamentos reais.</summary>
public sealed class AsaasProductionEmissaoEnsaioClient(IConfiguration config,
    IAsaasProductionEmissaoSimuladaTransport transporte)
{
    private const int MaxResponseBytes = 32768;
    private static readonly string[] SandboxFlags =
    [
        "SandboxWritesEnabled", "SandboxCheckoutEnabled", "SandboxPublicCheckoutEnabled",
        "SandboxMensalidadeCheckoutEnabled", "SandboxSegundaViaBeneficiarioEnabled",
        "SandboxWebhooksEnabled", "SandboxFinancialPostingEnabled", "SandboxWorkerEnabled",
        "SandboxReadProbeEnabled"
    ];

    private static bool ExplicitamenteFalso(string? value) => bool.TryParse(value, out var flag) && !flag;

    private void ExigirConfiguracao(AsaasProductionReferenceExpectation expectativa)
    {
        AsaasEnvironmentPolicy.Validate(config);
        if (config["Asaas:Environment"] != AsaasEnvironmentPolicy.Production ||
            !ExplicitamenteFalso(config["Asaas:Enabled"]) ||
            !config.GetValue<bool>("Asaas:Production:EmissionSimulationEnabled") ||
            config.GetValue<bool>("Asaas:Production:ReadOnlyProbeEnabled") ||
            SandboxFlags.Any(flag => !ExplicitamenteFalso(config["Asaas:" + flag])) ||
            !string.IsNullOrEmpty(config["Asaas:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:Sandbox:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:Production:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:WebhookAuthToken"]) ||
            !Guid.TryParse(config["Asaas:DatabaseIdentity"], out var database) ||
            !Guid.TryParse(config["Asaas:Production:AccountIdentity"], out var account) ||
            database == Guid.Empty || account == Guid.Empty || database == account ||
            database != expectativa.DatabaseIdentity || account != expectativa.AccountIdentity)
            throw new InvalidOperationException("Configuracao de emissao sintetica invalida.");
    }

    private static string Texto(JsonElement obj, string nome)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(nome, out var value) ||
            value.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(value.GetString()))
            throw new JsonException("Resposta sintetica incompleta.");
        return value.GetString()!;
    }

    public async Task<AsaasProductionEmissaoObservation> SimularAsync(
        AsaasProductionEmissaoEnsaioTicket ticket, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(transporte);
        if (ticket.Operacional) throw new InvalidOperationException("Ticket operacional proibido em ensaio.");
        var esperado = ticket.Expectativa;
        ExigirConfiguracao(esperado);
        // Um erro de transporte, cancelamento, resposta invalida ou timeout depois deste
        // ponto nao devolve o ticket: o estado persistido continua ReconciliacaoPendente.
        ticket.Consumir();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        timeout.Token.ThrowIfCancellationRequested();
        var resposta = await transporte.EmitirFicticioAsync(ticket.Payload, timeout.Token).WaitAsync(timeout.Token);
        if (resposta.Length is < 1 or > MaxResponseBytes)
            throw new JsonException("Resposta sintetica excede limite.");
        using var document = JsonDocument.Parse(resposta.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
        var root = document.RootElement;
        _ = AsaasWebhookFingerprint.Calculate(root); // rejeita propriedades duplicadas inclusive aninhadas
        var id = Texto(root, "id");
        var status = Texto(root, "status");
        if (id.Length is <= 4 or > 100 || !id.StartsWith("pay_", StringComparison.Ordinal) ||
            !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ||
            Texto(root, "externalReference") != esperado.Referencia ||
            Texto(root, "customer") != esperado.ClienteAsaasId || Texto(root, "billingType") != esperado.Meio ||
            !root.TryGetProperty("value", out var quantia) || quantia.ValueKind != JsonValueKind.Number ||
            !quantia.TryGetDecimal(out var valor) || valor != esperado.Valor ||
            !root.TryGetProperty("deleted", out var deleted) || deleted.ValueKind != JsonValueKind.False ||
            status != "PENDING" ||
            Texto(root, "invoiceUrl") != "https://checkout.synthetic.invalid/invoice/" + id)
            throw new InvalidOperationException("Resposta sintetica diverge da reserva.");
        timeout.Token.ThrowIfCancellationRequested();
        return new(esperado, id, status);
    }
}