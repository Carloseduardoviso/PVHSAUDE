using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

public sealed record AsaasClienteResumo(string Id, string ReferenciaExterna);
public sealed record AsaasCobrancaResumo(string Id, string ReferenciaExterna, string Status, string? UrlFatura,
    decimal? Valor = null, string? ClienteId = null, string? Meio = null);

public sealed record AsaasParcelamentoRemoto(
    string PrimeiroPagamentoId, string ParcelamentoId, string ReferenciaExterna,
    string ClienteId, string Meio, string? UrlFatura);

public sealed record AsaasParcelaRemota(string Id, string GrupoId, int Numero, decimal Valor,
    string ClienteId, string Meio, string ReferenciaExterna, string Status,
    DateTime? Vencimento = null);


/// <summary>
/// Operacoes primitivas de homologacao. Nao executar POST sem reserva persistente,
/// exclusao mutua por solicitacao e reconciliacao via referencia externa.
/// Nenhuma rota publica ou job chama este cliente nesta etapa.
/// </summary>
public sealed class AsaasSandboxOperacoesClient(HttpClient http, IConfiguration config, TimeProvider? tempoFinanceiro = null)
{

    private string ExigirCredencial(bool escrita)
    {
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            !string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal))
            throw new InvalidOperationException("Operacoes Asaas indisponiveis fora do Sandbox habilitado.");
        if (escrita && !config.GetValue<bool>("Asaas:SandboxWritesEnabled"))
            throw new InvalidOperationException("Criacao de registros Asaas Sandbox desabilitada.");
        return AsaasApiRequestPolicy.ExigirChaveSandbox(config);
    }

    private static string ReferenciaCliente(Guid vinculoId)
    {
        if (vinculoId == Guid.Empty) throw new ArgumentException("Vinculo invalido.", nameof(vinculoId));
        return "pvh-cliente-" + vinculoId.ToString("N");
    }

    private static void ValidarReferenciaCobranca(string referencia)
    {
        if (referencia is null || referencia.Length != 36 ||
            !referencia.StartsWith("pvh-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(referencia[4..], "N", out var guid) || guid == Guid.Empty)
            throw new ArgumentException("Referencia externa invalida.", nameof(referencia));
    }

    private HttpRequestMessage Preparar(HttpMethod metodo, string caminho, string chave, object? corpo = null)
    {
        var request = new HttpRequestMessage(metodo, AsaasApiRequestPolicy.CriarUri(AsaasEnvironmentPolicy.Sandbox, caminho));
        request.Headers.TryAddWithoutValidation("access_token", chave);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PVHSAUDE", "1.0"));
        if (corpo is not null) request.Content = JsonContent.Create(corpo);
        return request;
    }

    private async Task<JsonDocument> EnviarAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using (request)
        using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
    }

    private static string CampoObrigatorio(JsonElement obj, string nome)
    {
        if (!obj.TryGetProperty(nome, out var valor) || valor.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(valor.GetString()))
            throw new JsonException("Asaas retornou campo obrigatorio ausente: " + nome);
        return valor.GetString()!;
    }

    private static JsonElement? ResultadoUnico(JsonDocument documento, string referencia)
    {
        var raiz = documento.RootElement;
        if (!raiz.TryGetProperty("data", out var dados) || dados.ValueKind != JsonValueKind.Array)
            throw new JsonException("Lista Asaas invalida.");
        if (raiz.TryGetProperty("hasMore", out var continua) && continua.ValueKind == JsonValueKind.True)
            throw new InvalidOperationException("Consulta Asaas inconclusiva: existem outros resultados.");
        var itens = dados.EnumerateArray().ToArray();
        if (itens.Length == 0) return null;
        if (itens.Length != 1 || CampoObrigatorio(itens[0], "externalReference") != referencia)
            throw new InvalidOperationException("Referencia externa nao e unica ou nao corresponde ao solicitado.");
        return itens[0];
    }

    /// <summary>
    /// Diagnostico autenticado e exclusivamente GET. Nunca cria cobrancas,
    /// nao retorna dados de clientes e exige opt-in de leitura independente.
    /// </summary>
    public async Task<bool> VerificarConexaoSomenteLeituraAsync(CancellationToken ct)
    {
        if (!config.GetValue<bool>("Asaas:SandboxReadProbeEnabled"))
            throw new InvalidOperationException("Diagnostico de leitura nao autorizado.");
        var chave = ExigirCredencial(escrita: false);
        using var dados = await EnviarAsync(
            Preparar(HttpMethod.Get, "customers?limit=1&offset=0", chave), ct);
        var raiz = dados.RootElement;
        return raiz.ValueKind == JsonValueKind.Object &&
            raiz.TryGetProperty("data", out var clientes) &&
            clientes.ValueKind == JsonValueKind.Array;
    }

    /// <summary>Leitura autorizada por checkout ja validado. Nao cria nem modifica cobrancas.</summary>
    public async Task<(string? PixCopiaCola, string? QrCodeBase64, string? LinhaDigitavel)> ConsultarInstrucaoPagamentoAsync(
        string cobrancaAsaasId, string meio, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cobrancaAsaasId) || cobrancaAsaasId.Length > 100 ||
            !cobrancaAsaasId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ||
            meio is not ("PIX" or "BOLETO"))
            throw new ArgumentException("Cobranca ou meio invalido.");
        var chave = ExigirCredencial(escrita: false);
        var rota = "payments/" + Uri.EscapeDataString(cobrancaAsaasId) +
            (meio == "PIX" ? "/pixQrCode" : "/identificationField");
        using var doc = await EnviarAsync(Preparar(HttpMethod.Get, rota, chave), ct);
        var raiz = doc.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object) throw new JsonException("Resposta Asaas invalida.");
        if (meio == "PIX")
        {
            string? codigo = raiz.TryGetProperty("payload", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            string? imagem = raiz.TryGetProperty("encodedImage", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString() : null;
            string? expira = raiz.TryGetProperty("expirationDate", out var e) && e.ValueKind == JsonValueKind.String
                ? e.GetString() : null;
            if (!AsaasPixPayloadValidator.Valido(codigo) ||
                !AsaasPixPayloadValidator.ExpiracaoValida(expira, DateTimeOffset.UtcNow))
                return (null, null, null);
            // O payload PIX validado pode ser copiado mesmo sem imagem fornecida pelo Asaas.
            // Nunca construir QR ou renderizar Base64 invalido como PNG.
            if (imagem?.Length is not (> 0 and <= 100000))
                return (codigo, null, null);
            try
            {
                var bytes = Convert.FromBase64String(imagem);
                ReadOnlySpan<byte> assinaturaPng = stackalloc byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
                if (bytes.Length < 33 || bytes.Length > 75000 ||
                    !bytes.AsSpan().StartsWith(assinaturaPng) ||
                    !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8))
                    return (codigo, null, null);
            }
            catch (FormatException) { return (codigo, null, null); }
            return (codigo, imagem, null);
        }
        string? linha = raiz.TryGetProperty("identificationField", out var f) && f.ValueKind == JsonValueKind.String
            ? f.GetString() : null;
        return AsaasBoletoLinhaValidator.Valida(linha)
            ? (null, null, linha) : (null, null, null);
    }

    public async Task<AsaasClienteResumo?> BuscarClienteAsync(Guid vinculoId, CancellationToken ct)
    {
        var referencia = ReferenciaCliente(vinculoId);
        var chave = ExigirCredencial(escrita: false);
        using var dados = await EnviarAsync(Preparar(HttpMethod.Get,
            "customers?externalReference=" + Uri.EscapeDataString(referencia) + "&limit=2", chave), ct);
        var item = ResultadoUnico(dados, referencia);
        return item.HasValue ? new AsaasClienteResumo(CampoObrigatorio(item.Value, "id"), referencia) : null;
    }

    public async Task<AsaasCobrancaResumo?> BuscarCobrancaAsync(string referencia, CancellationToken ct)
    {
        ValidarReferenciaCobranca(referencia);
        var chave = ExigirCredencial(escrita: false);
        using var dados = await EnviarAsync(Preparar(HttpMethod.Get,
            "payments?externalReference=" + Uri.EscapeDataString(referencia) + "&limit=2", chave), ct);
        var item = ResultadoUnico(dados, referencia);
        return item.HasValue ? LerCobranca(item.Value, referencia) : null;
    }

    /// <summary>GET exclusivamente financeiro: conta exata, listagem completa e recibo fresco.
    /// Ausencia/ambiguidade nunca autoriza baixa ou estorno; nao substitui o checkout legado.</summary>
    public async Task<AsaasSandboxFinanceiroObservacao?> BuscarCobrancaFinanceiraAsync(string referencia, CancellationToken ct)
    {
        ValidarReferenciaCobranca(referencia);
        var scope = AsaasSandboxFinanceiroScope.Exigir(config);
        var chave = ExigirCredencial(escrita: false);
        scope.Revalidar(config);
        var tempo = tempoFinanceiro ?? TimeProvider.System;
        var inicio = tempo.GetTimestamp();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var conta = await EnviarFinanceiroAsync("myAccount/status/", chave, timeout.Token);
            if (CampoObrigatorio(conta.RootElement,"id") != scope.ContaRemota ||
                new[] { "commercialInfo", "bankAccountInfo", "documentation", "general" }
                    .Any(x => CampoObrigatorio(conta.RootElement,x) != "APPROVED"))
                return null;
            scope.Revalidar(config);
            using var lista = await EnviarFinanceiroAsync("payments?externalReference=" + referencia + "&limit=2&offset=0",
                chave, timeout.Token);
            scope.Revalidar(config);
            timeout.Token.ThrowIfCancellationRequested();
            var root = lista.RootElement;
            static bool IntExato(JsonElement root,string name,int n) => root.TryGetProperty(name,out var field) &&
                field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var v) && v == n;
            if (CampoObrigatorio(root,"object") != "list" ||
                !root.TryGetProperty("hasMore",out var more) || more.ValueKind != JsonValueKind.False ||
                !root.TryGetProperty("data",out var data) || data.ValueKind != JsonValueKind.Array ||
                data.GetArrayLength() > 1 || !IntExato(root,"limit",2) || !IntExato(root,"offset",0) ||
                !IntExato(root,"totalCount",data.GetArrayLength()) || data.GetArrayLength() == 0)
                return null;
            var p = data[0];
            var id = CampoObrigatorio(p,"id");
            var cliente = CampoObrigatorio(p,"customer");
            var meio = CampoObrigatorio(p,"billingType");
            var status = CampoObrigatorio(p,"status");
            static bool Id(string text,string prefix) => text.Length > prefix.Length && text.Length <= 100 &&
                text.StartsWith(prefix,StringComparison.Ordinal) && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
            if (!Id(id,"pay_") || !Id(cliente,"cus_") || CampoObrigatorio(p,"externalReference") != referencia ||
                meio is not ("PIX" or "BOLETO" or "CREDIT_CARD") ||
                !p.TryGetProperty("value",out var value) || value.ValueKind != JsonValueKind.Number ||
                !value.TryGetDecimal(out var valor) || valor <= 0 || decimal.Round(valor,2) != valor ||
                !p.TryGetProperty("deleted",out var deleted) || deleted.ValueKind != JsonValueKind.False ||
                status is not ("PENDING" or "OVERDUE" or "CONFIRMED" or "RECEIVED" or "REFUNDED" or "REFUND_REQUESTED" or
                    "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" or "AWAITING_CHARGEBACK_REVERSAL"))
                return null;
            var observacao = new AsaasSandboxFinanceiroObservacao(new(id,referencia,status,null,valor,cliente,meio),scope,inicio,tempo);
            observacao.ExigirVigente(config,scope);
            return observacao;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            return null; // resposta inconclusiva, nenhum efeito/retry
        }
    }

    private async Task<JsonDocument> EnviarFinanceiroAsync(string rota,string chave,CancellationToken ct,HttpMethod? metodo=null,object? corpo=null)
    {
        const int MaxBytes = 32768;
        using var request = Preparar(metodo ?? HttpMethod.Get,rota,chave,corpo);
        using var response = await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct).WaitAsync(ct);
        if ((response.StatusCode != System.Net.HttpStatusCode.OK &&
             (metodo != HttpMethod.Post || response.StatusCode != System.Net.HttpStatusCode.Created)) ||
            response.Headers.Location is not null ||
            (response.RequestMessage is { } final && (final.RequestUri != request.RequestUri || final.Method != request.Method)) ||
            response.Content.Headers.ContentType?.MediaType != "application/json" ||
            response.Content.Headers.ContentLength is > MaxBytes)
            throw new InvalidOperationException("Consulta financeira Sandbox inconclusiva.");
        await response.Content.LoadIntoBufferAsync(MaxBytes,ct).WaitAsync(ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).WaitAsync(ct);
        if (bytes.Length is < 1 or > MaxBytes) throw new JsonException("Resposta financeira excede limite.");
        var doc = JsonDocument.Parse(bytes,new JsonDocumentOptions {MaxDepth=32});
        try
        {
            _ = AsaasWebhookFingerprint.Calculate(doc.RootElement);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Resposta financeira invalida.");
            return doc;
        }
        catch { doc.Dispose(); throw; }
    }

    public Task<AsaasSandboxEmissaoConsulta<AsaasClienteResumo>> BuscarClienteParaEmissaoAsync(Guid vinculoId,CancellationToken ct) =>
        BuscarParaEmissaoAsync("customers",ReferenciaCliente(vinculoId),LerClienteEmissao,ct);

    public Task<AsaasSandboxEmissaoConsulta<AsaasCobrancaResumo>> BuscarCobrancaParaEmissaoAsync(string referencia,CancellationToken ct)
    {
        ValidarReferenciaCobranca(referencia);
        return BuscarParaEmissaoAsync("payments",referencia,LerCobrancaEmissao,ct);
    }

    private async Task<AsaasSandboxEmissaoConsulta<T>> BuscarParaEmissaoAsync<T>(string rota,string referencia,
        Func<JsonElement,string,T> ler,CancellationToken ct) where T:class
    {
        var scope=AsaasSandboxFinanceiroScope.ExigirEmissao(config);
        var chave=ExigirCredencial(escrita:true);
        scope.RevalidarEmissao(config);
        var tempo=tempoFinanceiro ?? TimeProvider.System;
        var inicio=tempo.GetTimestamp();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var conta=await EnviarFinanceiroAsync("myAccount/status/",chave,timeout.Token);
        if (CampoObrigatorio(conta.RootElement,"id")!=scope.ContaRemota ||
            new[] {"commercialInfo","bankAccountInfo","documentation","general"}
                .Any(x=>CampoObrigatorio(conta.RootElement,x)!="APPROVED"))
            throw new InvalidOperationException("Conta Sandbox de emissao nao confirmada.");
        scope.RevalidarEmissao(config);
        using var lista=await EnviarFinanceiroAsync(rota+"?externalReference="+referencia+"&limit=2&offset=0",chave,timeout.Token);
        var root=lista.RootElement;
        static bool IntExato(JsonElement r,string nome,int n) => r.TryGetProperty(nome,out var f) &&
            f.ValueKind==JsonValueKind.Number && f.TryGetInt32(out var v) && v==n;
        if (CampoObrigatorio(root,"object")!="list" ||
            !root.TryGetProperty("hasMore",out var more) || more.ValueKind!=JsonValueKind.False ||
            !root.TryGetProperty("data",out var data) || data.ValueKind!=JsonValueKind.Array ||
            data.GetArrayLength()>1 || !IntExato(root,"limit",2) || !IntExato(root,"offset",0) ||
            !IntExato(root,"totalCount",data.GetArrayLength()))
            throw new InvalidOperationException("Busca Sandbox incompleta ou ambigua; nao emitir.");
        T? resultado=data.GetArrayLength()==0 ? null : ler(data[0],referencia);
        var observacao=new AsaasSandboxEmissaoConsulta<T>(resultado,scope,referencia,tempo,inicio);
        observacao.ExigirVigente(config,scope,referencia);
        timeout.Token.ThrowIfCancellationRequested();
        return observacao;
    }

    private static bool IdEmissao(string id,string prefixo) => id.Length>prefixo.Length && id.Length<=100 &&
        id.StartsWith(prefixo,StringComparison.Ordinal) && id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '-');

    private static AsaasClienteResumo LerClienteEmissao(JsonElement item,string referencia)
    {
        var id=CampoObrigatorio(item,"id");
        if (!IdEmissao(id,"cus_") || CampoObrigatorio(item,"externalReference")!=referencia ||
            !item.TryGetProperty("notificationDisabled",out var notifications) || notifications.ValueKind!=JsonValueKind.True ||
            (item.TryGetProperty("deleted",out var deleted) && deleted.ValueKind!=JsonValueKind.False))
            throw new InvalidOperationException("Cliente Sandbox divergente ou notificacoes nao desativadas.");
        return new(id,referencia);
    }

    private static AsaasCobrancaResumo LerCobrancaEmissao(JsonElement item,string referencia)
    {
        var id=CampoObrigatorio(item,"id");
        var cliente=CampoObrigatorio(item,"customer");
        var meio=CampoObrigatorio(item,"billingType");
        var status=CampoObrigatorio(item,"status");
        if (!IdEmissao(id,"pay_") || !IdEmissao(cliente,"cus_") || CampoObrigatorio(item,"externalReference")!=referencia ||
            meio is not ("PIX" or "BOLETO" or "CREDIT_CARD") ||
            !item.TryGetProperty("value",out var val) || val.ValueKind!=JsonValueKind.Number ||
            !val.TryGetDecimal(out var valor) || valor<=0 || decimal.Round(valor,2)!=valor ||
            !item.TryGetProperty("deleted",out var deleted) || deleted.ValueKind!=JsonValueKind.False ||
            status is not ("PENDING" or "OVERDUE" or "CONFIRMED" or "RECEIVED" or "REFUNDED" or "REFUND_REQUESTED" or
                "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" or "AWAITING_CHARGEBACK_REVERSAL"))
            throw new InvalidOperationException("Cobranca Sandbox nao corresponde ao contrato de emissao.");
        var url=item.TryGetProperty("invoiceUrl",out var u) && u.ValueKind==JsonValueKind.String
            ? AsaasCartaoFaturaPolicy.UrlSandboxSegura(u.GetString()) : null;
        return new(id,referencia,status,url,valor,cliente,meio);
    }

    public async Task<AsaasClienteResumo> CriarClienteParaEmissaoAsync(Guid vinculoId,string nome,string cpfCnpj,
        AsaasSandboxEmissaoConsulta<AsaasClienteResumo> consulta,CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var referencia=ReferenciaCliente(vinculoId);
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length>200 || cpfCnpj is null ||
            cpfCnpj.Length is not (11 or 14) || !cpfCnpj.All(char.IsAsciiDigit))
            throw new ArgumentException("Dados de pagador invalidos.");
        var scope=AsaasSandboxFinanceiroScope.ExigirEmissao(config);
        var chave=ExigirCredencial(escrita:true);
        consulta.ConsumirAusencia(config,scope,referencia);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var doc=await EnviarFinanceiroAsync("customers",chave,timeout.Token,HttpMethod.Post,
            new {name=nome.Trim(),cpfCnpj,externalReference=referencia,notificationDisabled=true});
        var resultado=LerClienteEmissao(doc.RootElement,referencia);
        consulta.ExigirVigente(config,scope,referencia);
        timeout.Token.ThrowIfCancellationRequested();
        return resultado;
    }

    public async Task<AsaasCobrancaResumo> CriarCobrancaParaEmissaoAsync(AsaasCobrancaVinculo registro,string clienteAsaasId,
        AsaasSandboxEmissaoConsulta<AsaasCobrancaResumo> consulta,CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var payload=AsaasCobrancaAvulsaPayloadPolicy.PrepararSandbox(registro,clienteAsaasId);
        var scope=AsaasSandboxFinanceiroScope.ExigirEmissao(config);
        var chave=ExigirCredencial(escrita:true);
        consulta.ConsumirAusencia(config,scope,payload.ExternalReference);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var doc=await EnviarFinanceiroAsync("payments",chave,timeout.Token,HttpMethod.Post,payload);
        var criada=LerCobrancaEmissao(doc.RootElement,payload.ExternalReference);
        if (criada.Status!="PENDING" || criada.Valor!=payload.Value || criada.ClienteId!=payload.Customer ||
            criada.Meio!=payload.BillingType)
            throw new InvalidOperationException("Resposta de emissao Sandbox divergente da reserva.");
        consulta.ExigirVigente(config,scope,payload.ExternalReference);
        timeout.Token.ThrowIfCancellationRequested();
        return criada;
    }

    private static AsaasCobrancaResumo LerCobranca(JsonElement item, string referencia)
    {
        string? fatura = item.TryGetProperty("invoiceUrl", out var url) && url.ValueKind == JsonValueKind.String
            ? url.GetString() : null;
        decimal? valor = item.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDecimal() : null;
        string? cliente = item.TryGetProperty("customer", out var c) && c.ValueKind == JsonValueKind.String
            ? c.GetString() : null;
        string? meio = item.TryGetProperty("billingType", out var m) && m.ValueKind == JsonValueKind.String
            ? m.GetString() : null;
        return new AsaasCobrancaResumo(CampoObrigatorio(item, "id"), referencia,
            CampoObrigatorio(item, "status"), fatura, valor, cliente, meio);
    }

    public async Task<AsaasClienteResumo> CriarClienteAsync(Guid vinculoId, string nome, string cpfCnpj,
        CancellationToken ct)
    {
        var referencia = ReferenciaCliente(vinculoId);
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > 200)
            throw new ArgumentException("Nome do pagador invalido.", nameof(nome));
        if (cpfCnpj is null || (cpfCnpj.Length != 11 && cpfCnpj.Length != 14) ||
            !cpfCnpj.All(char.IsAsciiDigit))
            throw new ArgumentException("CPF/CNPJ deve conter apenas digitos.", nameof(cpfCnpj));
        var chave = ExigirCredencial(escrita: true);
        using var documento = await EnviarAsync(Preparar(HttpMethod.Post, "customers", chave,
            new { name = nome.Trim(), cpfCnpj, externalReference = referencia }), ct);
        if (CampoObrigatorio(documento.RootElement, "externalReference") != referencia)
            throw new JsonException("Asaas retornou cliente com referencia divergente.");
        return new AsaasClienteResumo(CampoObrigatorio(documento.RootElement, "id"), referencia);
    }

    private static AsaasParcelamentoRemoto LerPrimeiraParcela(JsonElement item, string referencia)
    {
        var id = CampoObrigatorio(item, "id");
        var grupo = CampoObrigatorio(item, "installment");
        var cliente = CampoObrigatorio(item, "customer");
        var meio = CampoObrigatorio(item, "billingType");
        if (CampoObrigatorio(item, "externalReference") != referencia || meio != "CREDIT_CARD")
            throw new InvalidOperationException("Parcelamento remoto nao corresponde ao pedido.");
        if (item.TryGetProperty("installmentNumber", out var numero) &&
            (numero.ValueKind != JsonValueKind.Number || numero.GetInt32() != 1))
            throw new InvalidOperationException("Resposta nao e a primeira parcela.");
        var url = item.TryGetProperty("invoiceUrl", out var fatura) &&
            fatura.ValueKind == JsonValueKind.String ? fatura.GetString() : null;
        return new AsaasParcelamentoRemoto(id, grupo, referencia, cliente, meio, url);
    }

    /// <summary>Consulta somente GET. Varios pagamentos da MESMA referencia sao esperados no grupo.</summary>
    public async Task<AsaasParcelamentoRemoto?> BuscarParcelamentoAsync(
        string referencia, CancellationToken ct)
    {
        ValidarReferenciaCobranca(referencia);
        var chave = ExigirCredencial(escrita: false);
        using var dados = await EnviarAsync(Preparar(HttpMethod.Get,
            "payments?externalReference=" + Uri.EscapeDataString(referencia) + "&limit=100", chave), ct);
        var raiz = dados.RootElement;
        if (!raiz.TryGetProperty("data", out var itens) || itens.ValueKind != JsonValueKind.Array ||
            raiz.TryGetProperty("hasMore", out var paginas) && paginas.ValueKind == JsonValueKind.True)
            throw new InvalidOperationException("Consulta Asaas de parcelas incompleta.");
        var pagamentos = itens.EnumerateArray().ToArray();
        if (pagamentos.Length == 0) return null;
        if (pagamentos.Length > 12) throw new InvalidOperationException("Parcelas em excesso.");
        var primeiro = pagamentos.FirstOrDefault(x =>
            x.TryGetProperty("installmentNumber", out var numero) &&
            numero.ValueKind == JsonValueKind.Number && numero.GetInt32() == 1);
        if (primeiro.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Primeira parcela ainda nao identificada.");
        var remota = LerPrimeiraParcela(primeiro, referencia);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in pagamentos)
        {
            if (CampoObrigatorio(item, "externalReference") != referencia ||
                CampoObrigatorio(item, "installment") != remota.ParcelamentoId ||
                CampoObrigatorio(item, "customer") != remota.ClienteId ||
                CampoObrigatorio(item, "billingType") != remota.Meio ||
                !ids.Add(CampoObrigatorio(item, "id")))
                throw new InvalidOperationException("Referencia contem grupos ou pagamentos divergentes.");
        }
        return remota;
    }

    /// <summary>Um unico POST mediante reserva ja marcada como incerta pelo orquestrador.</summary>
    public async Task<AsaasParcelamentoRemoto> CriarParcelamentoAsync(
        AsaasParcelamentoEmissao proposta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(proposta);
        if (!AsaasParcelamentoEmissaoPolicy.EscritaLiberada(config))
            throw new InvalidOperationException("Emissao parcelada Sandbox nao habilitada.");
        ValidarReferenciaCobranca(proposta.ExternalReference);
        if (proposta.BillingType != "CREDIT_CARD" ||
            proposta.InstallmentCount is < 2 or > 12 ||
            proposta.TotalValue <= 0 || decimal.Round(proposta.TotalValue, 2) != proposta.TotalValue ||
            string.IsNullOrWhiteSpace(proposta.Customer) ||
            proposta.Customer.Length > 100 ||
            !proposta.Customer.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Proposta parcelada invalida.");
        var chave = ExigirCredencial(escrita: true);
        using var dados = await EnviarAsync(Preparar(HttpMethod.Post, "payments", chave,
            new {
                customer = proposta.Customer, billingType = proposta.BillingType,
                installmentCount = proposta.InstallmentCount, totalValue = proposta.TotalValue,
                dueDate = proposta.DueDate, externalReference = proposta.ExternalReference
            }), ct);
        var primeira = LerPrimeiraParcela(dados.RootElement, proposta.ExternalReference);
        if (primeira.ClienteId != proposta.Customer)
            throw new InvalidOperationException("Cliente da primeira parcela diverge da reserva.");
        return primeira;
    }

    /// <summary>Confronta todas as parcelas, e nunca apenas o valor da primeira cobranca.</summary>
    public async Task<IReadOnlyList<AsaasParcelaVerificada>> ConferirParcelamentoAsync(AsaasParcelamentoRemoto remoto,
        int quantidade, decimal total, CancellationToken ct)
    {
        if (quantidade is < 2 or > 12 || total <= 0 ||
            string.IsNullOrWhiteSpace(remoto.ParcelamentoId) ||
            remoto.ParcelamentoId.Length > 100 ||
            !remoto.ParcelamentoId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Parcelamento remoto invalido.");
        var chave = ExigirCredencial(escrita: false);
        using var dados = await EnviarAsync(Preparar(HttpMethod.Get,
            "installments/" + Uri.EscapeDataString(remoto.ParcelamentoId) + "/payments", chave), ct);
        var raiz = dados.RootElement;
        if (!raiz.TryGetProperty("data", out var itens) || itens.ValueKind != JsonValueKind.Array ||
            raiz.TryGetProperty("hasMore", out var paginas) && paginas.ValueKind == JsonValueKind.True)
            throw new InvalidOperationException("Listagem de parcelas incompleta.");
        var parcelas = itens.EnumerateArray().ToArray();
        if (parcelas.Length != quantidade)
            throw new InvalidOperationException("Quantidade de parcelas Asaas divergente.");
        decimal soma = 0m;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var numeros = new HashSet<int>();
        var verificadas = new List<AsaasParcelaVerificada>(parcelas.Length);
        foreach (var item in parcelas)
        {
            if (CampoObrigatorio(item, "installment") != remoto.ParcelamentoId ||
                CampoObrigatorio(item, "customer") != remoto.ClienteId ||
                CampoObrigatorio(item, "billingType") != "CREDIT_CARD" ||
                CampoObrigatorio(item, "externalReference") != remoto.ReferenciaExterna ||
                !ids.Add(CampoObrigatorio(item, "id")) ||
                !item.TryGetProperty("installmentNumber", out var numero) ||
                numero.ValueKind != JsonValueKind.Number ||
                !numeros.Add(numero.GetInt32()) ||
                !item.TryGetProperty("value", out var valor) ||
                valor.ValueKind != JsonValueKind.Number)
                throw new InvalidOperationException("Dados ou numeracao das parcelas divergentes.");
            var id = CampoObrigatorio(item, "id");
            int indice = numero.GetInt32();
            decimal quantia = valor.GetDecimal();
            if (indice == 1 && id != remoto.PrimeiroPagamentoId)
                throw new InvalidOperationException("Primeiro pagamento nao corresponde a parcela 1.");
            if (quantia <= 0m || decimal.Round(quantia, 2) != quantia)
                throw new InvalidOperationException("Valor de parcela invalido.");
            verificadas.Add(new AsaasParcelaVerificada(id, indice, quantia));
            soma += quantia;
        }
        if (!ids.Contains(remoto.PrimeiroPagamentoId) ||
            !Enumerable.Range(1, quantidade).All(numeros.Contains) || soma != total)
            throw new InvalidOperationException("Conferencia de parcelas falhou.");
        return verificadas.OrderBy(x => x.Numero).ToArray();
    }

    /// <summary>Consulta autenticada individual, exclusivamente GET. Sem efeitos financeiros.</summary>
    public async Task<AsaasParcelaRemota> ConsultarParcelaAsync(string pagamentoId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pagamentoId) || pagamentoId.Length > 100 ||
            !pagamentoId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("ID de pagamento invalido.");
        var chave = ExigirCredencial(escrita: false);
        using var doc = await EnviarAsync(Preparar(HttpMethod.Get,
            "payments/" + Uri.EscapeDataString(pagamentoId), chave), ct);
        var item = doc.RootElement;
        var id = CampoObrigatorio(item, "id");
        var grupo = CampoObrigatorio(item, "installment");
        var referencia = CampoObrigatorio(item, "externalReference");
        ValidarReferenciaCobranca(referencia);
        if (id != pagamentoId ||
            !item.TryGetProperty("installmentNumber", out var numero) ||
            numero.ValueKind != JsonValueKind.Number ||
            !numero.TryGetInt32(out int sequencia) || sequencia is < 1 or > 12 ||
            !item.TryGetProperty("value", out var valor) ||
            valor.ValueKind != JsonValueKind.Number ||
            !valor.TryGetDecimal(out decimal quantia) || quantia <= 0m ||
            decimal.Round(quantia, 2) != quantia)
            throw new InvalidOperationException("Resposta individual de parcela invalida.");
        DateTime? vencimento = null;
        if (item.TryGetProperty("dueDate", out var data) &&
            data.ValueKind == JsonValueKind.String &&
            DateTime.TryParseExact(data.GetString(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var extraida) &&
            extraida.Year is >= 2000 and <= 2100)
            vencimento = extraida;
        return new AsaasParcelaRemota(id, grupo, sequencia, quantia,
            CampoObrigatorio(item, "customer"), CampoObrigatorio(item, "billingType"),
            referencia, CampoObrigatorio(item, "status"), vencimento);
    }

    public async Task<AsaasCobrancaResumo> CriarCobrancaAsync(AsaasCobrancaVinculo vinculo,
        string clienteAsaasId, CancellationToken ct)
    {
        var payload = AsaasCobrancaAvulsaPayloadPolicy.PrepararSandbox(vinculo, clienteAsaasId);
        var chave = ExigirCredencial(escrita: true);
        using var documento = await EnviarAsync(Preparar(HttpMethod.Post, "payments", chave, payload), ct);
        if (CampoObrigatorio(documento.RootElement, "externalReference") != vinculo.ReferenciaExterna)
            throw new JsonException("Asaas retornou cobranca com referencia divergente.");
        return LerCobranca(documento.RootElement, vinculo.ReferenciaExterna);
    }
}
