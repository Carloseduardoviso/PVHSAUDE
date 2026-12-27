using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionEmissaoEnsaioTests
{
    internal sealed class FakeTransport(Func<AsaasCobrancaAvulsaPayload, byte[]> response)
        : IAsaasProductionEmissaoSimuladaTransport
    {
        private int calls;
        public int Calls => calls;
        public AsaasCobrancaAvulsaPayload? Payload { get; private set; }
        public Task<ReadOnlyMemory<byte>> EmitirFicticioAsync(AsaasCobrancaAvulsaPayload payload, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Interlocked.Increment(ref calls);
            Payload = payload;
            return Task.FromResult<ReadOnlyMemory<byte>>(response(payload));
        }
    }

    internal static IConfiguration Config(Guid db, Guid account, bool optIn = true, bool active = false,
        string? key = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Asaas:Environment"] = "Production", ["Asaas:Enabled"] = active.ToString(),
            ["Asaas:Production:EmissionSimulationEnabled"] = optIn.ToString(),
            ["Asaas:DatabaseIdentity"] = db.ToString(), ["Asaas:Production:AccountIdentity"] = account.ToString(),
            ["Asaas:Production:ApiKey"] = key
        };
        foreach (var flag in new[] { "SandboxWritesEnabled", "SandboxCheckoutEnabled",
            "SandboxPublicCheckoutEnabled", "SandboxMensalidadeCheckoutEnabled",
            "SandboxSegundaViaBeneficiarioEnabled", "SandboxWebhooksEnabled",
            "SandboxFinancialPostingEnabled", "SandboxWorkerEnabled", "SandboxReadProbeEnabled" })
            values["Asaas:" + flag] = "false";
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    internal static byte[] Response(AsaasCobrancaAvulsaPayload p, string id,
        string status = "PENDING", decimal? value = null, string? customer = null,
        string? reference = null, string? method = null, bool deleted = false, string? url = null) =>
        JsonSerializer.SerializeToUtf8Bytes(new { id, customer = customer ?? p.Customer,
            billingType = method ?? p.BillingType, value = value ?? p.Value,
            externalReference = reference ?? p.ExternalReference, deleted, status,
            invoiceUrl = url ?? "https://checkout.synthetic.invalid/invoice/" + id });

    private sealed class HttpContractHandler(Func<HttpRequestMessage, int, string?, CancellationToken, Task<HttpResponseMessage>> response)
        : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public int Posts { get; private set; }
        public string? PostBody { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (request.RequestUri?.Scheme != "https" || request.RequestUri.Host != "api.asaas.com" ||
                request.RequestUri.Port != 443 || !request.Headers.TryGetValues("access_token", out var keys) ||
                keys.Single() != "$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET")
                throw new Exception("FAIL: destino/header de contrato");
            if (request.Method == HttpMethod.Post)
            {
                Posts++;
                if (request.RequestUri.AbsolutePath != "/v3/payments" || request.Content?.Headers.ContentType?.MediaType != "application/json")
                    throw new Exception("FAIL: POST fora do contrato");
                PostBody = await request.Content.ReadAsStringAsync(ct);
            }
            else if (request.Method != HttpMethod.Get || (request.RequestUri.AbsolutePath != "/v3/myAccount/status/" && request.RequestUri.AbsolutePath != "/v3/payments"))
                throw new Exception("FAIL: GET fora do contrato");
            return await response(request, Calls, PostBody, ct);
        }
    }

    private static IConfiguration HttpConfig(Guid db, Guid account, bool optIn = true)
    {
        var config = Config(db, account, optIn: false);
        config["Asaas:Production:HttpContractSimulationEnabled"] = optIn.ToString();
        config["Asaas:Production:RemoteAccountId"] = "account_synthetic";
        return config;
    }

    public static void RunRuntimePolicy()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        var db = Guid.NewGuid(); var account = Guid.NewGuid();
        var config = HttpConfig(db, account, false);
        var initial = AsaasProductionRuntimePolicy.Avaliar(config);
        Check(!initial.PodeOperar && !initial.Solicitado && initial.ConfiguracaoCoerente, "Runtime default-off mesmo com identidades");
        config["Asaas:Production:RuntimeEnabled"] = "true";
        var requested = AsaasProductionRuntimePolicy.Avaliar(config);
        Check(!requested.PodeOperar && requested.Solicitado && !requested.ConfiguracaoCoerente, "Opt-in nunca libera runtime Production");
        try { AsaasEnvironmentPolicy.Validate(config); throw new Exception("FAIL: policy startup deveria rejeitar"); }
        catch (InvalidOperationException) { Console.WriteLine("PASS: startup rejeita runtime Production solicitado"); }
        try { using var _ = AsaasProductionHttpEmissaoClient.CriarOperacional(config); throw new Exception("FAIL: fabrica operacional deveria rejeitar"); }
        catch (InvalidOperationException) { Console.WriteLine("PASS: fabrica operacional bloqueada sem transporte"); }
        config["Asaas:Production:RuntimeEnabled"] = "nao-bool";
        Check(!AsaasProductionRuntimePolicy.Avaliar(config).ConfiguracaoCoerente, "Flag runtime malformada bloqueada");
        config["Asaas:Production:RuntimeEnabled"] = "false";
        config["Asaas:Production:AccountIdentity"] = db.ToString();
        Check(!AsaasProductionRuntimePolicy.Avaliar(config).ConfiguracaoCoerente, "Conta e banco nao podem compartilhar identidade");
        var empty = new ConfigurationBuilder().Build();
        Check(!AsaasProductionRuntimePolicy.Avaliar(empty).PodeOperar, "Sem configuracao runtime desativado");
    }

    public static async Task Run(bool http = false, bool runtime = false)
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or JsonException or TimeoutException)
            { Console.WriteLine("PASS: " + label); return; }
            throw new Exception("FAIL: " + label);
        }
        var database = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        var dbId = Guid.NewGuid();
        var account = Guid.NewGuid();
        var plano = new Plano("Plano ficticio", null, 89.90m, Periodicidade.Mensal, null);
        await using var fixture = new Context(options, null!);
        var vencimento = new DateTime(2027, 1, 15);
        async Task<T> Use<T>(Func<AsaasProductionReservaEnsaioStore, Task<T>> work, Guid? conta = null)
        {
            await using var ctx = new Context(options, null!);
            return await work(new AsaasProductionReservaEnsaioStore(ctx, dbId, conta ?? account));
        }
        async Task<Guid> Reserve(string meio)
        {
            var adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
                plano.Id, plano.Nome, 89.90m, 0, "", "");
            var cliente = AsaasClienteVinculo.CriarParaAmbiente("Production", null, adesao.Id);
            cliente.VincularCliente("cus_" + Guid.NewGuid().ToString("N"));
            fixture.AddRange(adesao, cliente);
            await fixture.SaveChangesAsync();
            var req = Guid.NewGuid();
            _ = await Use(x => x.ReservarAdesaoAsync(req, adesao.Id, 89.90m, vencimento, meio, default));
            return req;
        }
        Task<AsaasProductionEmissaoEnsaioTicket?> Claim(Guid req) =>
            Use(x => x.PrepararEmissaoSimuladaAsync(req, default));
        Task<AsaasCobrancaVinculo> Read(Guid req) => fixture.AsaasCobrancas.AsNoTracking()
            .SingleAsync(x => x.SolicitacaoId == req);
        Task<AsaasProductionReferenceOutcome> Link(Guid req, AsaasProductionEmissaoObservation observation) =>
            Use(x => x.VincularEmissaoSimuladaAsync(req, observation, default));
        AsaasProductionEmissaoEnsaioClient Client(FakeTransport transport, IConfiguration? config = null) =>
            new(config ?? Config(dbId, account), transport);
        try
        {
            await fixture.Database.MigrateAsync();
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Production"}, {dbId}, {account})");
            fixture.Add(plano);
            await fixture.SaveChangesAsync();

            if (runtime)
            {
                const string identity = """{"id":"account_synthetic","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}""";
                const string empty = """{"object":"list","hasMore":false,"limit":2,"offset":0,"totalCount":0,"data":[]}""";
                IConfiguration ConfigRuntime()
                {
                    var config = Config(dbId, account, optIn:false);
                    config["Asaas:Production:RuntimeValidationEnabled"]="true";
                    config["Asaas:Production:RemoteAccountId"]="account_synthetic";
                    config["Asaas:Production:DatabaseServer"]=@"(localdb)\MSSQLLocalDB";
                    config["Asaas:Production:DatabaseName"]=database;
                    return config;
                }
                Context Open() => new(options,null!);
                HttpResponseMessage Reply(string json) => new(System.Net.HttpStatusCode.OK) { Content=new StringContent(json,Encoding.UTF8,"application/json") };
                string Payment(string? body)
                {
                    using var parsed=JsonDocument.Parse(body!);
                    var e=parsed.RootElement;
                    return JsonSerializer.Serialize(new { id="pay_"+Guid.NewGuid().ToString("N"), customer=e.GetProperty("customer").GetString(),
                        externalReference=e.GetProperty("externalReference").GetString(), billingType=e.GetProperty("billingType").GetString(),
                        value=e.GetProperty("value").GetDecimal(), dueDate=e.GetProperty("dueDate").GetString(), deleted=false,status="PENDING",invoiceUrl="https://www.asaas.com/i/fatura-ficticia" });
                }
                async Task RejectRuntime(Func<Task> call,string label)
                {
                    try { await call(); } catch(Exception e) when(e is InvalidOperationException or JsonException or HttpRequestException or OperationCanceledException)
                    { Console.WriteLine("PASS: "+label); return; }
                    throw new Exception("FAIL: "+label);
                }
                HttpContractHandler Handler(string list=empty, Func<string?,HttpResponseMessage>? post=null) =>
                    new((r,_,body,_)=>Task.FromResult(r.Method==HttpMethod.Post ? (post??(b=>Reply(Payment(b))))(body) :
                    r.RequestUri!.AbsolutePath=="/v3/myAccount/status/" ? Reply(identity) : Reply(list)));
                foreach(var meio in new[]{"PIX","BOLETO","CREDIT_CARD"})
                {
                    var req=await Reserve(meio); var ticket=(await Claim(req))!;
                    using var h=Handler(); using var client=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(ConfigRuntime(),Open,h);
                    var result=await client.EmitirAsync(ticket,default);
                    Check(h.Calls==3 && h.Posts==1 && result.Status=="PENDING","Adapter real valida conta/lista vazia antes do unico POST "+meio);
                    await RejectRuntime(()=>client.EmitirAsync(ticket,default),"Ticket consumido "+meio);
                    Check(await Link(req,result)==AsaasProductionReferenceOutcome.CorrespondenciaUnica && h.Posts==1,"Recibo vinculado sem reenvio "+meio);
                }
                foreach(var list in new[]{empty.Replace("false","true"),empty.Replace("totalCount\":0","totalCount\":1"),empty.Replace("limit\":2","limit\":3")})
                {
                    var req=await Reserve("PIX"); var ticket=(await Claim(req))!;
                    using var h=Handler(list); using var client=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(ConfigRuntime(),Open,h);
                    await RejectRuntime(()=>client.EmitirAsync(ticket,default),"Listagem inconclusiva nao autoriza envio");
                    Check(h.Posts==0 && await Claim(req) is null && (await Read(req)).Estado=="ReconciliacaoPendente","Sem POST e incerto duravel");
                }
                {
                    var req=await Reserve("PIX"); var ticket=(await Claim(req))!;
                    var row=await Read(req);
                    var cliente=await fixture.AsaasClientes.AsNoTracking().SingleAsync(x=>x.IntencaoVendaId==row.IntencaoVendaId);
                    var list=JsonSerializer.Serialize(new { @object="list",hasMore=false,limit=2,offset=0,totalCount=1,
                        data=new[]{new {id="pay_reconciliar",customer=cliente.ClienteAsaasId,externalReference=row.ReferenciaExterna,
                            billingType=row.Meio,value=row.Valor,deleted=false,status="PENDING"}} });
                    using var h=Handler(list);
                    using var client=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(ConfigRuntime(),Open,h);
                    await RejectRuntime(()=>client.EmitirAsync(ticket,default),"Referencia ja existe, nenhum POST");
                    var obs=await client.BuscarResultadoIncertoAsync(req,default);
                    Check(obs.Resultado==AsaasProductionReferenceOutcome.CorrespondenciaUnica && obs.PagamentoId=="pay_reconciliar" &&
                        h.Posts==0 && (await Read(req)).Estado=="ReconciliacaoPendente","GET unico tipado nao grava nem reenvia");
                    Check(await Use(x=>x.ConciliarResultadoAsync(req,obs,default))==AsaasProductionReferenceOutcome.CorrespondenciaUnica,
                        "Recibo GET vincula somente pela transacao existente");
                }
                {
                    var req=await Reserve("PIX"); var ticket=(await Claim(req))!;
                    await fixture.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={Guid.NewGuid()} WHERE Id=1");
                    try
                    {
                        using var h=Handler(); using var client=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(ConfigRuntime(),Open,h);
                        await RejectRuntime(()=>client.EmitirAsync(ticket,default),"Marcador persistido divergente");
                        Check(h.Calls==0,"SQL divergente sem HTTP");
                    }
                    finally { await fixture.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={account} WHERE Id=1"); }
                }
                {
                    var req=await Reserve("PIX"); var ticket=(await Claim(req))!;
                    var cfg=ConfigRuntime(); cfg["Asaas:Production:AccountIdentity"]=Guid.NewGuid().ToString();
                    using var h=Handler(); using var client=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(cfg,Open,h);
                    await RejectRuntime(()=>client.EmitirAsync(ticket,default),"Marcador/conta divergente bloqueia envio");
                    Check(h.Calls==0,"Identidade divergente sem HTTP");
                }
                {
                    var req=await Reserve("PIX"); var ticket=(await Claim(req))!;
                    using var h=Handler(post:_=>throw new HttpRequestException("synthetic"));
                    using(var client=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(ConfigRuntime(),Open,h))
                        await RejectRuntime(()=>client.EmitirAsync(ticket,default),"POST incerto bloqueado");
                    using var h2=Handler();
                    using var retry=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(ConfigRuntime(),Open,h2);
                    var observation=await retry.BuscarResultadoIncertoAsync(req,default);
                    Check(observation.Resultado==AsaasProductionReferenceOutcome.AusenciaInconclusiva && h2.Posts==0 &&
                        (await Read(req)).Estado=="ReconciliacaoPendente" && await Claim(req) is null,"Reinicio GET vazio nao libera POST");
                }
                {
                    var req=await Reserve("PIX"); var ticket=(await Claim(req))!; var cfg=ConfigRuntime();
                    using var h=new HttpContractHandler((r,_,_,_)=>{ if(r.RequestUri!.AbsolutePath=="/v3/myAccount/status/") return Task.FromResult(Reply(identity));
                        cfg["Asaas:Production:RemoteAccountId"]="account_changed"; return Task.FromResult(Reply(empty)); });
                    using var client=AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(cfg,Open,h);
                    await RejectRuntime(()=>client.EmitirAsync(ticket,default),"Drift apos GET bloqueia POST");
                    Check(h.Posts==0,"Drift sem envio");
                }
                {
                    using var h=Handler(); var cfg=ConfigRuntime(); cfg["Asaas:Production:RuntimeValidationEnabled"]="false";
                    await RejectRuntime(()=>Task.Run(()=>AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(cfg,Open,h)),"Validacao runtime default-off");
                    cfg=ConfigRuntime(); cfg["Asaas:Production:ApiKey"]="$aact_prod_fake_not_a_secret";
                    await RejectRuntime(()=>Task.Run(()=>AsaasProductionHttpEmissaoClient.CriarValidacaoOperacional(cfg,Open,h)),"Segredo real proibido em validacao");
                    cfg=ConfigRuntime();
                    await RejectRuntime(()=>Task.Run(()=>AsaasProductionHttpEmissaoClient.CriarOperacional(cfg,Open)),"Factory operacional permanece NO-GO");
                    Check(h.Calls==0,"Fabricas invalidas sem HTTP");
                }
                Check(!await fixture.AsaasBaixas.AnyAsync() && !await fixture.Pagamentos.AnyAsync(),"Sem baixa ou pagamento real");
                return;
            }
            if (http)
            {
                const string identity = """
                    {"id":"account_synthetic","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}
                    """;
                HttpResponseMessage Reply(string json, System.Net.HttpStatusCode code = System.Net.HttpStatusCode.OK) =>
                    new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
                string Payment(string? body, string url = "https://www.asaas.com/i/fatura-ficticia", string status = "PENDING")
                {
                    using var json = JsonDocument.Parse(body!);
                    var root = json.RootElement;
                    if (root.EnumerateObject().Count() != 5 ||
                        root.GetProperty("dueDate").GetString() != "2027-01-15" ||
                        root.GetProperty("value").GetDecimal() != 89.90m ||
                        root.TryGetProperty("creditCard", out _) || root.TryGetProperty("creditCardHolderInfo", out _))
                        throw new Exception("FAIL: payload oficial avulso");
                    return JsonSerializer.Serialize(new { id = "pay_" + Guid.NewGuid().ToString("N"),
                        customer = root.GetProperty("customer").GetString(),
                        billingType = root.GetProperty("billingType").GetString(),
                        externalReference = root.GetProperty("externalReference").GetString(),
                        value = root.GetProperty("value").GetDecimal(), dueDate = root.GetProperty("dueDate").GetString(), status, deleted = false, invoiceUrl = url });
                }
                async Task RejectHttp(Func<Task> run, string label)
                {
                    try { await run(); }
                    catch (Exception e) when (e is InvalidOperationException or JsonException or HttpRequestException or OperationCanceledException or ArgumentException)
                    { Console.WriteLine("PASS: " + label); return; }
                    throw new Exception("FAIL: " + label);
                }
                HttpContractHandler Handler(Func<string?, HttpResponseMessage>? result = null, string? accountJson = null) =>
                    new((request, _, body, _) => Task.FromResult(request.Method == HttpMethod.Get
                        ? Reply(accountJson ?? identity) : (result ?? (x => Reply(Payment(x))))(body)));

                foreach (var method in new[] { "PIX", "BOLETO", "CREDIT_CARD" })
                {
                    var requestHttp = await Reserve(method);
                    var ticket = (await Claim(requestHttp))!;
                    using var handler = Handler();
                    using var client = AsaasProductionHttpEmissaoClient.CriarEnsaio(HttpConfig(dbId, account), handler);
                    var receipt = await client.EmitirAsync(ticket, default);
                    using var body = JsonDocument.Parse(handler.PostBody!);
                    Check(receipt.Status == "PENDING" && handler.Calls == 2 && handler.Posts == 1 &&
                        body.RootElement.GetProperty("billingType").GetString() == method &&
                        body.RootElement.GetProperty("externalReference").GetString() == "pvh-" + requestHttp.ToString("N") &&
                        body.RootElement.GetProperty("value").GetDecimal() == 89.90m,
                        "Contrato GET conta e POST avulso estrito " + method);
                    Check(await Link(requestHttp, receipt) == AsaasProductionReferenceOutcome.CorrespondenciaUnica &&
                        (await Read(requestHttp)).Estado == "Criada", "Recibo tipado vincula sem baixa " + method);
                    await RejectHttp(() => client.EmitirAsync(ticket, default), "Ticket sem reenvio " + method);
                    Check(handler.Posts == 1 && !await fixture.AsaasBaixas.AnyAsync() && !await fixture.Pagamentos.AnyAsync(), "Sem POST repetido ou baixa " + method);
                }
                async Task Case(string label, HttpContractHandler handler, int posts = 1)
                {
                    using (handler)
                    using (var client = AsaasProductionHttpEmissaoClient.CriarEnsaio(HttpConfig(dbId, account), handler))
                    {
                        var requestHttp = await Reserve("CREDIT_CARD");
                        var ticket = (await Claim(requestHttp))!;
                        await RejectHttp(() => client.EmitirAsync(ticket, default), label);
                        await RejectHttp(() => client.EmitirAsync(ticket, default), "Sem replay " + label);
                        Check(handler.Posts == posts && (await Read(requestHttp)).Estado == "ReconciliacaoPendente" &&
                            await Claim(requestHttp) is null, "Incerto duravel " + label);
                    }
                }
                await Case("Conta remota divergente", Handler(accountJson: identity.Replace("account_synthetic","account_wrong")), 0);
                await Case("Conta nao aprovada", Handler(accountJson: identity.Replace("APPROVED","PENDING")), 0);
                await Case("POST redirecionado", Handler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.Redirect)
                    { Headers = { Location = new Uri("https://evil.invalid/") } }));
                await Case("POST erro servidor", Handler(_ => Reply("{}", System.Net.HttpStatusCode.InternalServerError)));
                await Case("POST status pago indevido", Handler(x => Reply(Payment(x, status: "RECEIVED"))));
                await Case("Resposta JSON duplicada", Handler(x => Reply(Payment(x).Replace("\"status\":\"PENDING\"","\"status\":\"PENDING\",\"status\":\"PENDING\""))));
                await Case("Referencia divergente", Handler(x => Reply(Payment(x).Replace("pvh-", "unknown-"))));
                await Case("Valor divergente", Handler(x => Reply(Payment(x).Replace("89.90", "90.00"))));
                await Case("Vencimento divergente", Handler(x => Reply(Payment(x).Replace("2027-01-15", "2027-01-16"))));
                await Case("Vencimento ausente", Handler(x => Reply(Payment(x).Replace("\"dueDate\":\"2027-01-15\",", ""))));
                await Case("Vencimento nao canonico", Handler(x => Reply(Payment(x).Replace("2027-01-15", "2027-01-15T00:00:00Z"))));
                await Case("Vencimento nulo", Handler(x => Reply(Payment(x).Replace("\"dueDate\":\"2027-01-15\"", "\"dueDate\":null"))));
                var invalidUrlIndex = 0;
                foreach (var url in new[] { "http://www.asaas.com/i/fatura-ficticia", "https://www.asaas.com.evil.invalid/i/fatura-ficticia",
                    "https://www.asaas.com/i/fatura-ficticia?redirect=x", "https://www.asaas.com/i/fatura%2Fficticia",
                    "https://www.asaas.com:444/i/fatura-ficticia", "https://user@www.asaas.com/i/fatura-ficticia",
                    "https://www.asaas.com/i/fatura-ficticia#x", "https://sandbox.asaas.com/i/fatura-ficticia" })
                    await Case("URL hospedada fora do contrato " + ++invalidUrlIndex, Handler(x => Reply(Payment(x,url))));
                await Case("Resposta acima de limite", Handler(_ => Reply(new string('a', 65537))));
                await Case("Cancelamento apos POST", new((request, _, _, _) => request.Method == HttpMethod.Get
                    ? Task.FromResult(Reply(identity)) : Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true))));
                await Case("Transporte incerto", new((request, _, _, _) => request.Method == HttpMethod.Get
                    ? Task.FromResult(Reply(identity)) : Task.FromException<HttpResponseMessage>(new HttpRequestException("synthetic"))));
                await Case("Timeout total apos POST", new(async (request, _, _, ct) =>
                {
                    if (request.Method == HttpMethod.Get) return Reply(identity);
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                    throw new Exception("FAIL: deadline");
                }));
                {
                    var mutable = HttpConfig(dbId, account);
                    using var driftHandler = new HttpContractHandler((request, _, body, _) =>
                    {
                        if (request.Method == HttpMethod.Get) return Task.FromResult(Reply(identity));
                        mutable["Asaas:Production:RemoteAccountId"] = "account_changed";
                        return Task.FromResult(Reply(Payment(body)));
                    });
                    using var driftClient = AsaasProductionHttpEmissaoClient.CriarEnsaio(mutable, driftHandler);
                    var reqDrift = await Reserve("PIX");
                    var driftTicket = (await Claim(reqDrift))!;
                    await RejectHttp(() => driftClient.EmitirAsync(driftTicket, default), "Drift configuracao apos POST bloqueia recibo");
                    mutable["Asaas:Production:RemoteAccountId"] = "account_synthetic";
                    await RejectHttp(() => driftClient.EmitirAsync(driftTicket, default), "Drift corrigido nao restaura ticket");
                    Check(driftHandler.Posts == 1 && (await Read(reqDrift)).Estado == "ReconciliacaoPendente" &&
                        await Claim(reqDrift) is null, "Drift apos POST mantem incerto");
                }
                var cfg = HttpConfig(dbId, account, false);
                using var off = Handler();
                await RejectHttp(() => Task.Run(() => AsaasProductionHttpEmissaoClient.CriarEnsaio(cfg, off)), "Sem opt-in do ensaio bloqueia transporte");
                Check(off.Calls == 0, "Default-off sem requisicao");
                cfg = HttpConfig(dbId, account);
                cfg["Asaas:Production:ApiKey"] = "$aact_prod_fake_not_for_use";
                await RejectHttp(() => Task.Run(() => AsaasProductionHttpEmissaoClient.CriarEnsaio(cfg, off)), "Credencial configurada bloqueia modo de ensaio");
                using var real = new HttpClientHandler();
                await RejectHttp(() => Task.Run(() => AsaasProductionHttpEmissaoClient.CriarEnsaio(HttpConfig(dbId, account), real)), "Handler de rede bloqueado no ensaio");
                return;
            }

            Check(typeof(AsaasProductionEmissaoEnsaioTicket).GetConstructors().Length == 0 &&
                typeof(AsaasProductionEmissaoObservation).GetConstructors().Length == 0 &&
                typeof(AsaasProductionEmissaoObservation).GetProperties().All(x => !x.CanWrite),
                "Ticket e recibo sem construcao publica");
            var request = await Reserve("PIX");
            await Reject(() => Use(x => x.PrepararEmissaoSimuladaAsync(request, default), Guid.NewGuid()),
                "Marcador de conta divergente bloqueia ticket");
            Check((await Read(request)).Estado == "Pendente", "Marcador divergente preserva reserva pendente");

            string? firstPayment = null;
            foreach (var meio in new[] { "PIX", "BOLETO", "CREDIT_CARD" })
            {
                var req = meio == "PIX" ? request : await Reserve(meio);
                var tickets = await Task.WhenAll(Claim(req), Claim(req));
                var ticket = tickets.Single(x => x is not null)!;
                Check(tickets.Count(x => x is not null) == 1 &&
                    (await Read(req)).Estado == "ReconciliacaoPendente" && await Claim(req) is null,
                    "Ticket unico e estado incerto duravel " + meio);
                var id = "pay_" + meio;
                firstPayment ??= id;
                var fake = new FakeTransport(p => Response(p, id));
                var client = Client(fake);
                var response = await client.SimularAsync(ticket, default);
                var payload = fake.Payload!;
                using var json = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(payload));
                var keys = json.RootElement.EnumerateObject().Select(x => x.Name).Order().ToArray();
                Check(fake.Calls == 1 && payload.BillingType == meio && payload.Value == 89.90m &&
                    payload.DueDate == "2027-01-15" && payload.ExternalReference == "pvh-" + req.ToString("N") &&
                    keys.SequenceEqual(new[] { "billingType", "customer", "dueDate", "externalReference", "value" }),
                    "Contrato avulso sem dados de cartao " + meio);
                await Reject(() => client.SimularAsync(ticket, default), "Ticket consumido impede reenvio " + meio);
                Check(fake.Calls == 1 &&
                    await Link(req, response) == AsaasProductionReferenceOutcome.CorrespondenciaUnica &&
                    (await Read(req)).CobrancaAsaasId == id, "Vinculo exato da resposta simulada " + meio);
                var updated = (await Read(req)).AtualizadoEmUtc;
                Check(await Link(req, response) == AsaasProductionReferenceOutcome.CorrespondenciaUnica &&
                    (await Read(req)).AtualizadoEmUtc == updated, "Replay de vinculo sem UPDATE " + meio);
            }

            var raceReq = await Reserve("PIX");
            var raceTicket = (await Claim(raceReq))!;
            var raceFake = new FakeTransport(p => Response(p, "pay_race"));
            async Task<AsaasProductionEmissaoObservation?> Attempt()
            {
                try { return await Client(raceFake).SimularAsync(raceTicket, default); }
                catch (InvalidOperationException) { return null; }
            }
            var attempts = await Task.WhenAll(Task.Run(Attempt), Task.Run(Attempt));
            Check(attempts.Count(x => x is not null) == 1 && raceFake.Calls == 1 &&
                (await Read(raceReq)).Estado == "ReconciliacaoPendente",
                "Consumo concorrente chama transporte ficticio uma vez");
            var configReq = await Reserve("PIX");
            var configTicket = (await Claim(configReq))!;
            var configFake = new FakeTransport(p => Response(p, "pay_config"));
            await Reject(() => Client(configFake, Config(dbId, Guid.NewGuid())).SimularAsync(configTicket, default),
                "Identidade config divergente bloqueia transporte");
            await Reject(() => Client(configFake, Config(dbId, account, optIn: false)).SimularAsync(configTicket, default),
                "Sem opt-in sintetico bloqueia transporte");
            await Reject(() => Client(configFake, Config(dbId, account, active: true)).SimularAsync(configTicket, default),
                "Production ativa bloqueia simulacao");
            await Reject(() => Client(configFake, Config(dbId, account, key: "$aact_prod_fake_not_a_secret")).SimularAsync(configTicket, default),
                "Chave API nao permitida no transporte ficticio");
            Check(configFake.Calls == 0, "Configuracoes rejeitadas nao invocam transporte");

            var failureReq = await Reserve("BOLETO");
            var failureTicket = (await Claim(failureReq))!;
            var failing = new FakeTransport(_ => throw new TimeoutException("Ficticio"));
            await Reject(() => Client(failing).SimularAsync(failureTicket, default), "Timeout deixa resultado incerto");
            await Reject(() => Client(failing).SimularAsync(failureTicket, default), "Timeout nao libera reenvio");
            Check(failing.Calls == 1 && await Claim(failureReq) is null &&
                (await Read(failureReq)).CobrancaAsaasId is null, "Timeout sem novo ticket nem vinculo");

            var cases = new (string Label, Func<AsaasCobrancaAvulsaPayload, byte[]> Response)[]
            {
                ("Valor divergente", p => Response(p, "pay_bad", value: 89.91m)),
                ("Referencia divergente", p => Response(p, "pay_bad", reference: "pvh-other")),
                ("Cliente divergente", p => Response(p, "pay_bad", customer: "cus_other")),
                ("Meio divergente", p => Response(p, "pay_bad", method: "BOLETO")),
                ("Exclusao", p => Response(p, "pay_bad", deleted: true)),
                ("Status nao pendente", p => Response(p, "pay_bad", status: "RECEIVED")),
                ("Id invalido", p => Response(p, "cus_wrong")),
                ("URL nao ficticia", p => Response(p, "pay_bad", url: "https://www.example.com/invoice/pay_bad")),
                ("URL trocada", p => Response(p, "pay_bad", url: "https://checkout.synthetic.invalid/invoice/pay_other")),
                ("JSON malformado", _ => Encoding.UTF8.GetBytes("{malformed")),
                ("JSON ambiguo", p => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Response(p, "pay_bad"))
                    .Replace("\"id\":\"pay_bad\"", "\"id\":\"pay_bad\",\"id\":\"pay_other\""))),
                ("Resposta acima do limite", _ => new byte[65537])
            };
            foreach (var item in cases)
            {
                var req = await Reserve("PIX");
                var ticket = (await Claim(req))!;
                var transport = new FakeTransport(item.Response);
                await Reject(() => Client(transport).SimularAsync(ticket, default), item.Label + " rejeitado");
                Check(transport.Calls == 1 && await Claim(req) is null &&
                    (await Read(req)).Estado == "ReconciliacaoPendente", item.Label + " preserva incerto");
            }

            var duplicateReq = await Reserve("PIX");
            var duplicateReceipt = await Client(new FakeTransport(p => Response(p, firstPayment!)))
                .SimularAsync((await Claim(duplicateReq))!, default);
            await Reject(() => Link(duplicateReq, duplicateReceipt), "Pagamento remoto ja vinculado a outra origem bloqueado");
            var driftReq = await Reserve("PIX");
            var driftReceipt = await Client(new FakeTransport(p => Response(p, "pay_drift")))
                .SimularAsync((await Claim(driftReq))!, default);
            await Reject(() => Link(duplicateReq, driftReceipt), "Recibo de outra reserva bloqueado");
            var drift = await Read(driftReq);
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET Valor=90.00 WHERE Id={drift.Id}");
            await Reject(() => Link(driftReq, driftReceipt), "Drift local apos simulacao bloqueia vinculo");
            Check((await Read(driftReq)).CobrancaAsaasId is null &&
                await fixture.AsaasCobrancas.CountAsync(x => x.CobrancaAsaasId != null) == 3 &&
                !await fixture.AsaasBaixas.AnyAsync() && !await fixture.Pagamentos.AnyAsync(),
                "Somente tres vinculos ficticios, sem baixa ou pagamentos");
        }
        finally { await fixture.Database.EnsureDeletedAsync(); }
    }
}