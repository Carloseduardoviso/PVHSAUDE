using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Porta GET/POST do contrato oficial, pronta somente para ensaio com handler ficticio.
/// Fabrica operacional bloqueada, sem registro DI, rota, chave real, baixa ou ativacao.
/// Um futuro transporte operacional exige homologacao e handler sem redirecionamento.
/// </summary>
public sealed class AsaasProductionHttpEmissaoClient : IDisposable
{
    private const int MaxResponseBytes = 32768;
    private const string TokenEnsaio = "$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET";
    private const string ContaEnsaio = "account_synthetic";
    private readonly IConfiguration config;
    private readonly HttpClient http;

    private AsaasProductionHttpEmissaoClient(IConfiguration config, HttpMessageHandler handler)
    {
        this.config = config;
        http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public static AsaasProductionHttpEmissaoClient CriarOperacional(IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        // Bloqueio deliberado nao e configuravel; nenhum socket/credencial e alocado.
        throw new InvalidOperationException("Runtime Production nao homologado.");
    }

    public static AsaasProductionHttpEmissaoClient CriarEnsaio(IConfiguration config, HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(handler);
        ExigirEnsaio(config);
        // Apenas handler terminal de teste. Nenhum HttpClient, handler de rede conhecido,
        // chain delegante ou credencial configurada pode ingressar neste modo.
        if (handler is HttpClientHandler or SocketsHttpHandler or DelegatingHandler)
            throw new InvalidOperationException("Handler de rede nao permitido no ensaio.");
        return new(config, handler);
    }

    private static (Guid Db, Guid Conta) ExigirEnsaio(IConfiguration config)
    {
        if (!AsaasProductionRuntimePolicy.Avaliar(config).ConfiguracaoCoerente ||
            !AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:HttpContractSimulationEnabled"]) ||
            config["Asaas:Production:RemoteAccountId"] != ContaEnsaio ||
            config.GetValue<bool>("Asaas:Production:ReadOnlyProbeEnabled") ||
            config.GetValue<bool>("Asaas:Production:EmissionSimulationEnabled") ||
            !string.IsNullOrEmpty(config["Asaas:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:Sandbox:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:Production:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:WebhookAuthToken"]) ||
            !Guid.TryParse(config["Asaas:DatabaseIdentity"], out var db) || db == Guid.Empty ||
            !Guid.TryParse(config["Asaas:Production:AccountIdentity"], out var conta) || conta == Guid.Empty || conta == db)
            throw new InvalidOperationException("Configuracao de contrato HTTP ficticio divergente.");
        return (db, conta);
    }

    private static bool Id(string? value, string prefixo, int max) =>
        value is { Length: > 4 } && value.Length <= max && value.StartsWith(prefixo, StringComparison.Ordinal) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string Texto(JsonElement root, string nome)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nome, out var value) ||
            value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new JsonException("Resposta de contrato Asaas incompleta.");
        return value.GetString()!;
    }

    private void ExigirTicket(AsaasProductionEmissaoEnsaioTicket ticket)
    {
        var (db, conta) = ExigirEnsaio(config);
        var e = ticket.Expectativa;
        var p = ticket.Payload;
        if (db != e.DatabaseIdentity || conta != e.AccountIdentity ||
            e.ReservaId == Guid.Empty || e.SolicitacaoId == Guid.Empty || e.ClienteVinculoId == Guid.Empty ||
            e.AtualizadoEmUtc is null || e.Referencia != "pvh-" + e.SolicitacaoId.ToString("N") ||
            !Id(e.ClienteAsaasId, "cus_", 100) || e.Meio is not ("PIX" or "BOLETO" or "CREDIT_CARD") ||
            e.Valor <= 0 || decimal.Round(e.Valor, 2) != e.Valor || e.Vencimento == default ||
            p.Customer != e.ClienteAsaasId || p.BillingType != e.Meio || p.Value != e.Valor ||
            p.ExternalReference != e.Referencia || p.DueDate != e.Vencimento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Ticket HTTP nao corresponde a reserva persistida.");
    }

    // GET/POST construidos somente aqui, para caminhos fixos e endpoint oficial.
    private async Task<JsonDocument> EnviarAsync(HttpMethod metodo, string rota, AsaasCobrancaAvulsaPayload? payload, CancellationToken ct)
    {
        var uri = AsaasApiRequestPolicy.CriarUri(AsaasEnvironmentPolicy.Production, rota);
        using var request = new HttpRequestMessage(metodo, uri);
        request.Headers.Add("access_token", TokenEnsaio);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PVHSAUDE", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (payload is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).WaitAsync(ct);
        if ((response.StatusCode != HttpStatusCode.OK &&
             (metodo != HttpMethod.Post || response.StatusCode != HttpStatusCode.Created)) ||
            response.Headers.Location is not null ||
            (response.RequestMessage is { } final && (final.RequestUri != uri || final.Method != metodo)) ||
            response.Content.Headers.ContentType?.MediaType != "application/json" ||
            response.Content.Headers.ContentLength is > MaxResponseBytes)
            throw new InvalidOperationException("Resposta HTTP de contrato inconclusiva.");
        await response.Content.LoadIntoBufferAsync(MaxResponseBytes, ct).WaitAsync(ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).WaitAsync(ct);
        if (bytes.Length is < 1 or > MaxResponseBytes) throw new JsonException("Resposta HTTP excede limite.");
        var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        try
        {
            _ = AsaasWebhookFingerprint.Calculate(document.RootElement);
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    public async Task<AsaasProductionEmissaoObservation> EmitirAsync(AsaasProductionEmissaoEnsaioTicket ticket, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ExigirTicket(ticket);
        // O store persistiu ReconciliacaoPendente antes de emitir ticket. Toda falha
        // apos consumo exige GET de conciliacao; jamais devolve ou repete o POST.
        ticket.Consumir();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        deadline.Token.ThrowIfCancellationRequested();
        using var identidade = await EnviarAsync(HttpMethod.Get, "myAccount/status/", null, deadline.Token);
        var a = identidade.RootElement;
        if (Texto(a, "id") != ContaEnsaio ||
            new[] { "commercialInfo", "bankAccountInfo", "documentation", "general" }.Any(x => Texto(a, x) != "APPROVED"))
            throw new InvalidOperationException("Conta Production ficticia divergente ou nao aprovada.");

        ExigirTicket(ticket); // revalidar configuracao e identidade antes do unico POST
        deadline.Token.ThrowIfCancellationRequested();
        using var pagamento = await EnviarAsync(HttpMethod.Post, "payments", ticket.Payload, deadline.Token);
        var root = pagamento.RootElement;
        var e = ticket.Expectativa;
        var pagamentoId = Texto(root, "id");
        if (!Id(pagamentoId, "pay_", 100) || Texto(root, "externalReference") != e.Referencia ||
            Texto(root, "customer") != e.ClienteAsaasId || Texto(root, "billingType") != e.Meio ||
            !root.TryGetProperty("value", out var quantia) || quantia.ValueKind != JsonValueKind.Number ||
            !quantia.TryGetDecimal(out var valor) || valor != e.Valor ||
            !root.TryGetProperty("deleted", out var deleted) || deleted.ValueKind != JsonValueKind.False ||
            Texto(root, "status") != "PENDING" || AsaasCartaoFaturaPolicy.UrlProductionSegura(Texto(root, "invoiceUrl")) is null)
            throw new InvalidOperationException("Resposta HTTP nao corresponde a reserva persistida.");
        ExigirTicket(ticket); // drift apos POST continua incerto, sem vinculo
        deadline.Token.ThrowIfCancellationRequested();
        // Nenhuma URL, PAN, resposta bruta ou credencial sai no recibo.
        return new(e, pagamentoId, "PENDING");
    }

    public void Dispose() => http.Dispose();
}