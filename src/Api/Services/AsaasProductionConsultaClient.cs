using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Observacao de conciliacao somente leitura, sem permissao de baixa ou cobranca.</summary>
public sealed record AsaasProductionPaymentObservation(string Status);

public enum AsaasProductionReferenceOutcome
{
    AusenciaInconclusiva,
    CorrespondenciaUnica
}

/// <summary>Observacao consultiva, inclusive quando nenhuma cobranca e encontrada.
/// Nenhum resultado autoriza reenvio, baixa ou estorno.</summary>
public sealed class AsaasProductionReferenceObservation
{
    public AsaasProductionReferenceOutcome Resultado { get; }
    public string? PagamentoId { get; }
    public string? Status { get; }
    internal AsaasProductionReferenceExpectation Expectativa { get; }
    internal bool Operacional { get; }

    // Nao e um DTO de entrada; apenas o cliente GET pode produzir o recibo neste fluxo.
    internal AsaasProductionReferenceObservation(AsaasProductionReferenceOutcome resultado,
        string? pagamentoId, string? status, AsaasProductionReferenceExpectation expectativa, bool operacional=false)
    {
        Resultado = resultado;
        PagamentoId = pagamentoId;
        Status = status;
        Expectativa = expectativa; Operacional=operacional;
    }
}

// Snapshot minimo, sem chave, token ou payload privado. Nunca recebido de uma rota.
internal sealed record AsaasProductionReferenceExpectation(Guid DatabaseIdentity, Guid AccountIdentity,
    Guid ReservaId, Guid SolicitacaoId, Guid? MensalidadeId, Guid? IntencaoVendaId,
    Guid ClienteVinculoId, Guid? Titular, string ClienteAsaasId, string Referencia, decimal Valor,
    DateTime Vencimento, string Meio, DateTime? AtualizadoEmUtc,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] Guid? ContratoId=null);

/// <summary>Snapshot emitido pelo store de ensaio sob lease, sem construcao publica.</summary>
public sealed class AsaasProductionFilaConsulta
{
    internal AsaasProductionFilaConsultaSnapshot Snapshot { get; }
    internal AsaasProductionFilaConsulta(AsaasProductionFilaConsultaSnapshot snapshot) => Snapshot = snapshot;
}

/// <summary>Recibo de GET consultivo; nao autoriza baixa, estorno ou conclusao de fila.</summary>
public sealed class AsaasProductionEventoObservation
{
    public string StatusRemoto { get; }
    internal decimal? TotalEstornado { get; }
    internal bool Operacional { get; }
    internal AsaasProductionFilaConsultaSnapshot Snapshot { get; }
    internal AsaasProductionEventoObservation(AsaasProductionFilaConsultaSnapshot snapshot, string statusRemoto,bool operacional=false,decimal? totalEstornado=null)
    {
        Snapshot = snapshot;
        StatusRemoto = statusRemoto; Operacional=operacional; TotalEstornado=totalEstornado;
    }
}

internal sealed record AsaasProductionFilaConsultaSnapshot(string EventoId, string Tipo, string PagamentoId,
    string PayloadHash, Guid LeaseId, DateTime LeaseAteUtc, int Tentativas, bool ExigeLedger,
    AsaasProductionReferenceExpectation Local,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool SchemaPersistente = false);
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

    private (string Key, string Account, Guid DatabaseIdentity, Guid AccountIdentity) ExigirConfiguracao()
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

        return (key, account!, database, identity);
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
        var uri = AsaasApiRequestPolicy.CriarUri(AsaasEnvironmentPolicy.Production, rota);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Add("access_token", key);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PVHSAUDE", "1.0"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).WaitAsync(ct);
        if (response.StatusCode != HttpStatusCode.OK || response.Headers.Location is not null ||
            (response.RequestMessage is { } final && (final.RequestUri != uri || final.Method != HttpMethod.Get)) ||
            response.Content.Headers.ContentType?.MediaType != "application/json" ||
            response.Content.Headers.ContentLength is > MaxResponseBytes)
            throw new InvalidOperationException("Consulta Production inconclusiva.");
        await response.Content.LoadIntoBufferAsync(MaxResponseBytes, ct).WaitAsync(ct);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct).WaitAsync(ct),
            new JsonDocumentOptions { MaxDepth = 32 });
    }

    /// <summary>
    /// Confere IDs, referencia, valor, meio e exclusao contra a expectativa local.
    /// Resultado consultivo: nao prova marcador SQL nem substitui conciliacao transacional.
    /// </summary>
    public async Task<AsaasProductionPaymentObservation> ConsultarAsync(
        AsaasCobrancaVinculo cobranca, AsaasClienteVinculo cliente, CancellationToken ct,
        Guid? beneficiarioMensalidadeConfirmado = null)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        ArgumentNullException.ThrowIfNull(cliente);
        AsaasCobrancaAvulsaPayloadPolicy.ExigirOrigemProduction(
            cobranca, cliente, beneficiarioMensalidadeConfirmado);
        if (cobranca.Estado != "Criada")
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
            vinculo != cobranca.SolicitacaoId ||
            valor <= 0 || decimal.Round(valor, 2) != valor || meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Expectativa de cobranca invalida.");

        var (key, account, _, _) = ExigirConfiguracao();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await ExigirContaRemotaAsync(key, account, timeout.Token);

        // Nenhum POST, retry automatico, fallback de ambiente ou URL definida pelo chamador.
        using var pagamento = await GetAsync("payments/" + pagamentoId, key, timeout.Token);
        var p = pagamento.RootElement;
        var status = ConferirPagamento(p, pagamentoId!, referencia, clienteId!, valor, meio);
        return new AsaasProductionPaymentObservation(status);
    }

    private async Task ExigirContaRemotaAsync(string key, string account, CancellationToken ct)
    {
        using var identidade = await GetAsync("myAccount/status/", key, ct);
        var a = identidade.RootElement;
        ExigirObjetoSemDuplicatas(a);
        if (Texto(a, "id") != account ||
            new[] { "commercialInfo", "bankAccountInfo", "documentation", "general" }
                .Any(field => Texto(a, field) != "APPROVED"))
            throw new InvalidOperationException("Identidade ou aprovacao da conta Production nao confirmada.");
    }

    private static string ConferirPagamento(JsonElement p, string pagamentoId, string referencia,
        string clienteId, decimal valor, string meio)
    {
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
        return status;
    }

    private static bool InteiroIgual(JsonElement element, string nome, int esperado) =>
        element.TryGetProperty(nome, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var numero) && numero == esperado;

    /// <summary>
    /// Observa somente uma reserva avulsa com resultado incerto. Uma listagem vazia,
    /// ainda que completa, nao prova que a tentativa de emissao falhou.
    /// Nao persiste o identificador nem modifica o estado local.
    /// </summary>
    public async Task<AsaasProductionReferenceObservation> BuscarResultadoIncertoAsync(
        AsaasCobrancaVinculo cobranca, AsaasClienteVinculo cliente, CancellationToken ct,
        Guid? beneficiarioMensalidadeConfirmado = null)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        ArgumentNullException.ThrowIfNull(cliente);
        AsaasCobrancaAvulsaPayloadPolicy.ExigirOrigemProduction(
            cobranca, cliente, beneficiarioMensalidadeConfirmado);
        if (cobranca.Estado != "ReconciliacaoPendente" || cobranca.CobrancaAsaasId is not null ||
            cobranca.QuantidadeParcelas != 1 || cobranca.ParcelamentoAsaasId is not null)
            throw new InvalidOperationException("Reserva Production nao corresponde a resultado incerto avulso.");

        var referencia = cobranca.ReferenciaExterna;
        var clienteId = cliente.ClienteAsaasId;
        var valor = cobranca.Valor;
        var meio = cobranca.Meio;
        if (cobranca.SolicitacaoId == Guid.Empty || referencia != "pvh-" + cobranca.SolicitacaoId.ToString("N") ||
            !Identificador(clienteId, 100) || !clienteId!.StartsWith("cus_", StringComparison.Ordinal) ||
            clienteId.Length <= 4 || valor <= 0 || decimal.Round(valor, 2) != valor ||
            meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Expectativa de conciliacao invalida.");

        var (key, account, databaseIdentity, accountIdentity) = ExigirConfiguracao();
        if (cobranca.Id == Guid.Empty || cliente.Id == Guid.Empty || cobranca.Vencimento == default)
            throw new ArgumentException("Identidade de reserva invalida.");
        var expectativa = new AsaasProductionReferenceExpectation(databaseIdentity, accountIdentity,
            cobranca.Id, cobranca.SolicitacaoId, cobranca.MensalidadeId, cobranca.IntencaoVendaId,
            cliente.Id, beneficiarioMensalidadeConfirmado, clienteId!, referencia, valor,
            cobranca.Vencimento, meio, cobranca.AtualizadoEmUtc);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await ExigirContaRemotaAsync(key, account, timeout.Token);

        // A segunda linha detecta ambiguidade; nunca paginar ou repetir uma consulta inconclusiva.
        using var lista = await GetAsync("payments?externalReference=" + referencia + "&limit=2&offset=0",
            key, timeout.Token);
        var root = lista.RootElement;
        ExigirObjetoSemDuplicatas(root);
        if (Texto(root, "object") != "list" ||
            !root.TryGetProperty("hasMore", out var hasMore) || hasMore.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array ||
            !InteiroIgual(root, "limit", 2) || !InteiroIgual(root, "offset", 0) ||
            !InteiroIgual(root, "totalCount", data.GetArrayLength()) || data.GetArrayLength() > 1)
            throw new InvalidOperationException("Listagem Production incompleta ou ambigua.");

        if (data.GetArrayLength() == 0)
            return new(AsaasProductionReferenceOutcome.AusenciaInconclusiva, null, null, expectativa);

        var p = data[0];
        ExigirObjetoSemDuplicatas(p);
        var pagamentoId = Texto(p, "id");
        if (!Identificador(pagamentoId, 100) || !pagamentoId.StartsWith("pay_", StringComparison.Ordinal) ||
            pagamentoId.Length <= 4)
            throw new JsonException("Identificador de pagamento invalido.");

        var status = ConferirPagamento(p, pagamentoId, referencia, clienteId!, valor, meio);
        // Apenas os estados reconhecidos no dominio sao observaveis por este fluxo.
        if (status is not ("PENDING" or "OVERDUE" or "CONFIRMED" or "RECEIVED" or "REFUNDED" or
            "REFUND_REQUESTED" or "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" or "AWAITING_CHARGEBACK_REVERSAL"))
            throw new JsonException("Status de conciliacao nao reconhecido.");

        return new(AsaasProductionReferenceOutcome.CorrespondenciaUnica, pagamentoId, status, expectativa);
    }

    /// <summary>Somente GET, para snapshot de lease emitido em ensaio, sem escrever no banco.</summary>
    public async Task<AsaasProductionEventoObservation> ObservarEventoAsync(
        AsaasProductionFilaConsulta consulta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var snapshot = consulta.Snapshot;
        var local = snapshot.Local;
        var (key, account, databaseIdentity, accountIdentity) = ExigirConfiguracao();
        if (databaseIdentity != local.DatabaseIdentity || accountIdentity != local.AccountIdentity ||
            snapshot.LeaseId == Guid.Empty || snapshot.LeaseAteUtc <= DateTime.UtcNow ||
            !AsaasEventoFinanceiroPolicy.EventoSuportado(snapshot.Tipo) ||
            !Identificador(snapshot.PagamentoId, 100) ||
            !snapshot.PagamentoId.StartsWith("pay_", StringComparison.Ordinal) || snapshot.PagamentoId.Length <= 4 ||
            !Identificador(local.ClienteAsaasId, 100) ||
            !local.ClienteAsaasId.StartsWith("cus_", StringComparison.Ordinal) || local.ClienteAsaasId.Length <= 4 ||
            local.SolicitacaoId == Guid.Empty || local.Referencia != "pvh-" + local.SolicitacaoId.ToString("N") ||
            local.Valor <= 0 || decimal.Round(local.Valor, 2) != local.Valor ||
            local.Meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new InvalidOperationException("Snapshot de consulta Production invalido.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await ExigirContaRemotaAsync(key, account, timeout.Token);
        using var pagamento = await GetAsync("payments/" + snapshot.PagamentoId, key, timeout.Token);
        var status = ConferirPagamento(pagamento.RootElement, snapshot.PagamentoId, local.Referencia,
            local.ClienteAsaasId, local.Valor, local.Meio);
        if (!AsaasEventoFinanceiroPolicy.Conciliavel(snapshot.Tipo, status) ||
            snapshot.LeaseAteUtc <= DateTime.UtcNow)
            throw new InvalidOperationException("Evento Production nao conciliavel ou lease expirado.");
        return new(snapshot, status);
    }
}
