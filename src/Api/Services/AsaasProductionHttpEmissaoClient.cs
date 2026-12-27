using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Infra.Data.Base;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Adaptador GET/POST oficial com escopo SQL e modo de validacao descartavel.
/// Fabrica operacional bloqueada, sem registro DI, rota, chave real, baixa ou ativacao.
/// O transporte operacional depende do gate global, sem registro DI nesta versao.
/// </summary>
public sealed class AsaasProductionHttpEmissaoClient : IDisposable
{
    private const int MaxResponseBytes = 32768;
    private const string TokenEnsaio = "$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET";
    private const string ContaEnsaio = "account_synthetic";
    private readonly IConfiguration config;
    private readonly HttpClient http;
    private readonly AsaasProductionRuntimeScope? runtime;
    private readonly Func<Context>? contexto;

    private AsaasProductionHttpEmissaoClient(IConfiguration config, HttpMessageHandler handler,
        AsaasProductionRuntimeScope? runtime = null, Func<Context>? contexto = null, bool ownsHandler = false)
    {
        this.config = config; this.runtime=runtime; this.contexto=contexto;
        http = new HttpClient(handler, disposeHandler: ownsHandler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public static AsaasProductionHttpEmissaoClient CriarOperacional(IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        // Bloqueio deliberado nao e configuravel; nenhum socket/credencial e alocado.
        throw new InvalidOperationException("Runtime Production nao homologado.");
    }

    /// <summary>Factory de transporte oficial; check de NO-GO ocorre antes de qualquer
    /// alocacao de handler, acesso a contexto ou leitura de credencial.</summary>
    public static AsaasProductionHttpEmissaoClient CriarOperacional(IConfiguration config, Func<Context> contexto)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(contexto);
        return CriarComEscopo(config,contexto,AsaasProductionRuntimeScope.Exigir(config,validacao:false),null);
    }
    internal static AsaasProductionHttpEmissaoClient CriarComEscopo(IConfiguration config,Func<Context> contexto,AsaasProductionRuntimeScope scope,HttpMessageHandler? handler,bool ownsHandler=true)
    {
        _=scope.Revalidar(config);
        if(scope.Capacidade is not ("Emission" or "Worker")) throw new InvalidOperationException("Capacidade HTTP Production invalida.");
        if(scope.Validacao)
        {
            if(handler is null or HttpClientHandler or SocketsHttpHandler or DelegatingHandler) throw new InvalidOperationException("Handler de rede proibido em validacao.");
            return new(config,handler,scope,contexto,ownsHandler);
        }
        if(handler is not null) throw new InvalidOperationException("Handler externo proibido em Production.");
        // Sem IHttpClientFactory/handlers de resiliencia, proxy, cookies, redirect ou
        // callback TLS permissivo. POST nunca tem retry de aplicacao.
        return new(config,new SocketsHttpHandler { AllowAutoRedirect=false, UseCookies=false, UseProxy=false,
            AutomaticDecompression=DecompressionMethods.None, ConnectTimeout=TimeSpan.FromSeconds(5),MaxConnectionsPerServer=2 },
            scope,contexto,ownsHandler:true);
    }

    /// <summary>Mesmo algoritmo operacional, somente escopo LocalDB GUID e segredo
    /// sintetico, sem handler de rede conhecido. Nao concede capacidade operacional.</summary>
    public static AsaasProductionHttpEmissaoClient CriarValidacaoOperacional(IConfiguration config,Func<Context> contexto,HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(handler);
        var scope=AsaasProductionRuntimeScope.Exigir(config,validacao:true);
        if (handler is HttpClientHandler or SocketsHttpHandler or DelegatingHandler)
            throw new InvalidOperationException("Handler de rede proibido em validacao.");
        return new(config,handler,scope,contexto);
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
        if(runtime is not null && runtime.Capacidade!="Emission") throw new InvalidOperationException("Capacidade de emissao obrigatoria.");
        var (db, conta) = runtime is null ? ExigirEnsaio(config) : (runtime.Db,runtime.Conta);
        if (runtime is not null) _=runtime.Revalidar(config);
        if (ticket.Operacional != (runtime is {Validacao:false})) throw new InvalidOperationException("Ticket incompatível com a capacidade Production.");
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
    private async Task<JsonDocument> EnviarAsync(HttpMethod metodo, string rota, object? payload, CancellationToken ct)
    {
        var uri = AsaasApiRequestPolicy.CriarUri(AsaasEnvironmentPolicy.Production, rota);
        using var request = new HttpRequestMessage(metodo, uri);
        request.Headers.Add("access_token", runtime is null ? TokenEnsaio : runtime.Revalidar(config));
        if (runtime is not null) { request.Version=HttpVersion.Version11; request.VersionPolicy=HttpVersionPolicy.RequestVersionExact; request.Headers.ConnectionClose=true; }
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
        if(runtime is not null) await ExigirSnapshotAsync(ticket.Expectativa,deadline.Token);
        await ExigirContaAsync(deadline.Token);
        if(runtime is not null)
        {
            var resultado=await BuscarReferenciaAsync(ticket.Expectativa,deadline.Token);
            if(resultado.Resultado!=AsaasProductionReferenceOutcome.AusenciaInconclusiva)
                throw new InvalidOperationException("Referencia existente exige conciliacao; nenhum POST.");
            // Ausencia completa e ticket duravel de primeira tentativa, ambos
            // exigidos. Nenhuma repeticao em caso incerto.
            await ExigirSnapshotAsync(ticket.Expectativa,deadline.Token);
        }

        ExigirTicket(ticket); // revalidar configuracao e identidade antes do unico POST
        deadline.Token.ThrowIfCancellationRequested();
        using var pagamento = await EnviarAsync(HttpMethod.Post, "payments", ticket.Payload, deadline.Token);
        var root = pagamento.RootElement;
        var e = ticket.Expectativa;
        var pagamentoId = Texto(root, "id");
        var url=AsaasCartaoFaturaPolicy.UrlProductionSegura(Texto(root,"invoiceUrl"));
        if (!Id(pagamentoId, "pay_", 100) || Texto(root, "externalReference") != e.Referencia ||
            Texto(root, "customer") != e.ClienteAsaasId || Texto(root, "billingType") != e.Meio ||
            Texto(root, "dueDate") != ticket.Payload.DueDate ||
            !root.TryGetProperty("value", out var quantia) || quantia.ValueKind != JsonValueKind.Number ||
            !quantia.TryGetDecimal(out var valor) || valor != e.Valor ||
            !root.TryGetProperty("deleted", out var deleted) || deleted.ValueKind != JsonValueKind.False ||
            Texto(root, "status") != "PENDING" || url is null)
            throw new InvalidOperationException("Resposta HTTP nao corresponde a reserva persistida.");
        if(runtime is not null) await ExigirSnapshotAsync(ticket.Expectativa,deadline.Token);
        ExigirTicket(ticket); // drift apos POST continua incerto, sem vinculo
        deadline.Token.ThrowIfCancellationRequested();
        // URL hospedada apenas no recibo interno operacional; nao retorna PAN, credencial ou corpo.
        return new(e, pagamentoId, "PENDING",runtime is {Validacao:false},runtime is {Validacao:false}?url:null);
    }

    private async Task ExigirContaAsync(CancellationToken ct)
    {
        using var identidade=await EnviarAsync(HttpMethod.Get,"myAccount/status/",null,ct);
        var a=identidade.RootElement;
        if(Texto(a,"id")!=(runtime?.ContaRemota??ContaEnsaio) ||
            new[]{"commercialInfo","bankAccountInfo","documentation","general"}.Any(x=>Texto(a,x)!="APPROVED"))
            throw new InvalidOperationException("Conta Production divergente ou nao aprovada.");
    }

    private async Task ExigirSnapshotAsync(AsaasProductionReferenceExpectation expectation,CancellationToken ct)
    {
        if(runtime is null || contexto is null || await runtime.SnapshotAsync(contexto,config,expectation.SolicitacaoId,ct)!=expectation)
            throw new InvalidOperationException("Snapshot de reserva Production divergente.");
    }

    private async Task<AsaasProductionReferenceObservation> BuscarReferenciaAsync(AsaasProductionReferenceExpectation e,CancellationToken ct)
    {
        using var doc=await EnviarAsync(HttpMethod.Get,"payments?externalReference="+e.Referencia+"&limit=2&offset=0",null,ct);
        var root=doc.RootElement;
        bool Int(string name,int value)=>root.TryGetProperty(name,out var prop)&&prop.ValueKind==JsonValueKind.Number&&prop.TryGetInt32(out var n)&&n==value;
        if(Texto(root,"object")!="list" || !root.TryGetProperty("hasMore",out var more)||more.ValueKind!=JsonValueKind.False ||
            !root.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Array||data.GetArrayLength()>1 ||
            !Int("limit",2)||!Int("offset",0)||!Int("totalCount",data.GetArrayLength()))
            throw new InvalidOperationException("Listagem Production incompleta ou ambigua.");
        if(data.GetArrayLength()==0) return new(AsaasProductionReferenceOutcome.AusenciaInconclusiva,null,null,e,runtime is {Validacao:false});
        var p=data[0]; var id=Texto(p,"id"); var status=Texto(p,"status");
        if(!Id(id,"pay_",100)||Texto(p,"externalReference")!=e.Referencia||Texto(p,"customer")!=e.ClienteAsaasId||
            Texto(p,"billingType")!=e.Meio||!p.TryGetProperty("value",out var quantia)||quantia.ValueKind!=JsonValueKind.Number||
            !quantia.TryGetDecimal(out var valor)||valor!=e.Valor||!p.TryGetProperty("deleted",out var deleted)||deleted.ValueKind!=JsonValueKind.False||
            status is not ("PENDING" or "OVERDUE" or "CONFIRMED" or "RECEIVED" or "REFUNDED" or "REFUND_REQUESTED" or
                "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" or "AWAITING_CHARGEBACK_REVERSAL"))
            throw new InvalidOperationException("Referencia Production nao corresponde a reserva.");
        return new(AsaasProductionReferenceOutcome.CorrespondenciaUnica,id,status,e,runtime is {Validacao:false});
    }

    /// <summary>Recuperacao apos reinicio: apenas GET de identidade/referencia e
    /// snapshot SQL fresco, nunca cria ticket ou autoriza reenvio.</summary>
    public async Task<AsaasProductionReferenceObservation> BuscarResultadoIncertoAsync(Guid solicitacao,CancellationToken ct)
    {
        if(runtime?.Capacidade!="Emission"||contexto is null) throw new InvalidOperationException("Adaptador Production nao configurado.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var e=await runtime.SnapshotAsync(contexto,config,solicitacao,deadline.Token);
        await ExigirContaAsync(deadline.Token);
        var result=await BuscarReferenciaAsync(e,deadline.Token);
        await ExigirSnapshotAsync(e,deadline.Token);
        _=runtime.Revalidar(config); deadline.Token.ThrowIfCancellationRequested();
        return result;
    }
    internal async Task<AsaasProductionEventoObservation> ObservarEventoRuntimeAsync(AsaasProductionFilaConsulta consulta,CancellationToken ct)
    {
        if(runtime?.Capacidade!="Worker"||contexto is null) throw new InvalidOperationException("Capacidade worker obrigatoria.");
        var e=consulta.Snapshot;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        async Task Conferir()
        {
            _=runtime.Revalidar(config);
            await using var ctx=contexto();
            var atual=await AsaasProductionFilaEnsaioStore.CriarRuntime(ctx,runtime,config)
                .PrepararConsultaAsync(e.EventoId,e.LeaseId,deadline.Token);
            if(atual.Snapshot!=e) throw new InvalidOperationException("Lease/snapshot Production divergente.");
        }
        await Conferir();
        if(!Id(e.PagamentoId,"pay_",100)) throw new InvalidOperationException("Pagamento Production invalido.");
        await ExigirContaAsync(deadline.Token);
        using var doc=await EnviarAsync(HttpMethod.Get,"payments/"+e.PagamentoId,null,deadline.Token);
        var p=doc.RootElement; var status=Texto(p,"status");
        if(Texto(p,"id")!=e.PagamentoId||Texto(p,"externalReference")!=e.Local.Referencia||Texto(p,"customer")!=e.Local.ClienteAsaasId||
            Texto(p,"billingType")!=e.Local.Meio||!p.TryGetProperty("value",out var value)||value.ValueKind!=JsonValueKind.Number||
            !value.TryGetDecimal(out var quantia)||quantia!=e.Local.Valor||!p.TryGetProperty("deleted",out var deleted)||deleted.ValueKind!=JsonValueKind.False||
            !AsaasEventoFinanceiroPolicy.Conciliavel(e.Tipo,status))
            throw new InvalidOperationException("Evento Production nao conciliavel.");
        decimal? estornado=status=="REFUNDED"?ExigirEstornoIntegral(p,e.Local.Valor):null;
        await Conferir(); deadline.Token.ThrowIfCancellationRequested();
        return new(e,status,!runtime.Validacao,estornado);
    }
    // API Asaas retorna refunds[].status (DONE/PENDING/CANCELLED) e value.
    // Apenas o somatorio comprovado de todos DONE, exatamente integral, estorna.
    private static decimal ExigirEstornoIntegral(JsonElement pagamento,decimal esperado)
    {
        if(!pagamento.TryGetProperty("refunds",out var refunds)||refunds.ValueKind!=JsonValueKind.Array||
            refunds.GetArrayLength() is <1 or >100)
            throw new InvalidOperationException("Estorno Production sem comprovante integral.");
        decimal total=0; bool pendente=false;
        var fingerprints=new HashSet<string>(StringComparer.Ordinal);
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in refunds.EnumerateArray())
        {
            var status=Texto(item,"status");
            if(status is not ("DONE" or "PENDING" or "CANCELLED") ||
                !item.TryGetProperty("value",out var value)||value.ValueKind!=JsonValueKind.Number||
                !value.TryGetDecimal(out var valor)||valor<=0||valor>esperado||decimal.Round(valor,2)!=valor ||
                !fingerprints.Add(AsaasWebhookFingerprint.Calculate(item)))
                throw new InvalidOperationException("Comprovante de estorno Production invalido.");
            if(item.TryGetProperty("id",out var id))
            {
                if(id.ValueKind!=JsonValueKind.String||id.GetString() is not {Length: >0 and <=150} key||
                    !key.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_')||!ids.Add(key))
                    throw new InvalidOperationException("Identidade de estorno Production ambigua.");
            }
            if(status=="DONE")
            {
                if(valor>esperado-total) throw new InvalidOperationException("Estorno Production excede valor.");
                total+=valor;
            }
            else if(status=="PENDING") pendente=true;
        }
        if(total!=esperado||pendente) throw new InvalidOperationException("Estorno Production parcial ou pendente.");
        return total;
    }
    private void ExigirClienteScope(AsaasProductionClienteClaim claim)
    {
        if(runtime?.Capacidade!="Emission"||runtime.Autoridade is not { } autoridade||
            autoridade.Adesao!=claim.Adesao||autoridade.Titular!=claim.Titular||claim.Tentativa is null||claim.Id==Guid.Empty)
            throw new InvalidOperationException("Cliente fora da autoridade Production.");
        _=runtime.Revalidar(config);
    }
    private static AsaasClienteResumo ConferirCliente(JsonElement p,AsaasProductionClienteClaim e)
    {
        var id=Texto(p,"id");
        if(!Id(id,"cus_",100)||Texto(p,"externalReference")!=e.Referencia||Texto(p,"name")!=e.Nome||
            Texto(p,"cpfCnpj")!=e.Cpf||!p.TryGetProperty("notificationDisabled",out var notify)||notify.ValueKind!=JsonValueKind.True||
            (p.TryGetProperty("deleted",out var deleted)&&deleted.ValueKind!=JsonValueKind.False))
            throw new InvalidOperationException("Cliente Production diverge da origem.");
        return new(id,e.Referencia);
    }
    internal async Task<AsaasProductionClienteConsulta> BuscarClienteCheckoutAsync(AsaasProductionClienteClaim e,CancellationToken ct)
    {
        ExigirClienteScope(e);
        await ExigirContaAsync(ct);
        using var doc=await EnviarAsync(HttpMethod.Get,"customers?externalReference="+e.Referencia+"&limit=2&offset=0",null,ct);
        var root=doc.RootElement;
        bool Int(string name,int value)=>root.TryGetProperty(name,out var p)&&p.ValueKind==JsonValueKind.Number&&p.TryGetInt32(out var n)&&n==value;
        if(Texto(root,"object")!="list"||!root.TryGetProperty("hasMore",out var more)||more.ValueKind!=JsonValueKind.False||
            !root.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Array||data.GetArrayLength()>1||
            !Int("limit",2)||!Int("offset",0)||!Int("totalCount",data.GetArrayLength()))
            throw new InvalidOperationException("Listagem de cliente Production inconclusiva.");
        var result=data.GetArrayLength()==0?null:ConferirCliente(data[0],e);
        ExigirClienteScope(e);return new(e,runtime!,result);
    }
    internal async Task<AsaasClienteResumo> CriarClienteCheckoutAsync(AsaasProductionClienteClaim e,AsaasProductionClienteConsulta consulta,CancellationToken ct)
    {
        ExigirClienteScope(e);consulta.Consumir(e,runtime!);
        ExigirClienteScope(e);
        // Somente dados minimos do pagador, notificacoes desativadas. Sem retry.
        using var doc=await EnviarAsync(HttpMethod.Post,"customers",
            new {name=e.Nome,cpfCnpj=e.Cpf,externalReference=e.Referencia,notificationDisabled=true},ct);
        var result=ConferirCliente(doc.RootElement,e);
        ExigirClienteScope(e);return result;
    }
    internal async Task<string?> ConsultarLinkCheckoutAsync(AsaasProductionReferenceExpectation e,string pagamentoId,CancellationToken ct)
    {
        if(runtime?.Capacidade!="Emission"||runtime.Autoridade is not { } autoridade||
            autoridade.Adesao!=e.IntencaoVendaId||autoridade.Mensalidade!=e.MensalidadeId||autoridade.Titular!=e.Titular||
            e.DatabaseIdentity!=runtime.Db||e.AccountIdentity!=runtime.Conta||!Id(pagamentoId,"pay_",100))
            throw new InvalidOperationException("Link fora da autoridade Production.");
        await ExigirContaAsync(ct);
        using var doc=await EnviarAsync(HttpMethod.Get,"payments/"+pagamentoId,null,ct);
        var p=doc.RootElement;
        if(Texto(p,"id")!=pagamentoId||Texto(p,"externalReference")!=e.Referencia||Texto(p,"customer")!=e.ClienteAsaasId||
            Texto(p,"billingType")!=e.Meio||!p.TryGetProperty("value",out var value)||value.ValueKind!=JsonValueKind.Number||
            !value.TryGetDecimal(out var v)||v!=e.Valor||!p.TryGetProperty("deleted",out var deleted)||deleted.ValueKind!=JsonValueKind.False)
            throw new InvalidOperationException("Cobranca Production diverge do checkout.");
        _=runtime.Revalidar(config);
        return Texto(p,"status") is "PENDING" or "OVERDUE" ? AsaasCartaoFaturaPolicy.UrlProductionSegura(Texto(p,"invoiceUrl")):null;
    }
    public void Dispose() => http.Dispose();
}