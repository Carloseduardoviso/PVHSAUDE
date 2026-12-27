using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasSandboxEmissaoStrictTests
{
    internal const string EmptyList = """
        {"object":"list","hasMore":false,"limit":2,"offset":0,"totalCount":0,"data":[]}
        """;
    internal static IConfiguration Settings(bool enabled = true) => AsaasSandboxFinanceiroStrictTests.Config(new()
    {
        ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
        ["Asaas:SandboxWritesEnabled"] = enabled.ToString(), ["Asaas:SandboxCheckoutEnabled"] = "true"
    });
    private static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception("FAIL: "+label);
        Console.WriteLine("PASS: "+label);
    }
    private static async Task Reject(Func<Task> action,string label)
    {
        try { await action(); }
        catch (Exception e) when (e is InvalidOperationException or JsonException or HttpRequestException or ArgumentException)
        { Console.WriteLine("PASS: "+label); return; }
        throw new Exception("FAIL: "+label);
    }
    internal static string Payment(string id,string reference,string status,decimal value,string customer,string method,
        string url = "https://sandbox.asaas.com/i/fatura-ficticia") =>
        JsonSerializer.Serialize(new { id, externalReference=reference,status,value,customer,billingType=method,deleted=false,invoiceUrl=url });
    internal static string Customer(string id,string reference) => JsonSerializer.Serialize(new
        { id, externalReference=reference, notificationDisabled=true, deleted=false });
    private sealed class Handler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage,Task<HttpResponseMessage>>> responses = new();
        public int AccountGets { get; private set; }
        public int Gets { get; private set; }
        public int Posts { get; private set; }
        public string? PostBody { get; private set; }
        public string AccountJson { get; set; } = AsaasSandboxFinanceiroStrictTests.AccountJson;
        public void Enqueue(string json) => responses.Enqueue(_=>Task.FromResult(AsaasSandboxFinanceiroStrictTests.Reply(json)));
        public void Enqueue(Func<HttpRequestMessage,Task<HttpResponseMessage>> response) => responses.Enqueue(response);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if (request.RequestUri?.Host != "api-sandbox.asaas.com" || request.RequestUri.Scheme != "https" ||
                !request.Headers.TryGetValues("access_token",out var keys) || keys.Single() != AsaasSandboxFinanceiroStrictTests.Key)
                throw new Exception("FAIL: destino/credencial do contrato");
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request))
            {
                AccountGets++;
                return AsaasSandboxFinanceiroStrictTests.Reply(AccountJson);
            }
            if (request.Method == HttpMethod.Get) Gets++;
            else if(request.Method == HttpMethod.Post)
            {
                Posts++;
                PostBody = await request.Content!.ReadAsStringAsync(ct);
            }
            else throw new Exception("FAIL: metodo inesperado");
            if (!responses.TryDequeue(out var next)) throw new Exception("FAIL: chamada inesperada");
            return await next(request);
        }
    }

    public static async Task Run()
    {
        var registro = new AsaasCobrancaVinculo(Guid.NewGuid(),null,Guid.NewGuid(),89.90m,new DateTime(2027,1,15),"PIX");
        var config = Settings();
        var reference = registro.ReferenciaExterna;
        foreach(var json in new[] { "{}", "{\"data\":[]}", EmptyList.Replace("\"hasMore\":false","\"hasMore\":\"false\""),
            EmptyList.Replace("\"hasMore\":false","\"hasMore\":true"), EmptyList.Replace("\"totalCount\":0","\"totalCount\":1"),
            EmptyList.Replace("\"offset\":0","\"offset\":1"), EmptyList.Replace("\"limit\":2","\"limit\":1") })
        {
            using var handler = new Handler(); using var http = new HttpClient(handler);
            handler.Enqueue(json);
            var api = new AsaasSandboxOperacoesClient(http,config);
            await Reject(()=>api.BuscarCobrancaParaEmissaoAsync(reference,default),"GET incompleto nunca prova ausencia");
            Check(handler.Posts == 0,"GET invalido sem POST");
        }
        {
            using var handler=new Handler(); using var http=new HttpClient(handler);
            handler.Enqueue(EmptyList);
            handler.Enqueue(Payment("pay_ficticio",reference,"PENDING",registro.Valor,"cus_fixture","PIX"));
            var api=new AsaasSandboxOperacoesClient(http,config);
            var consulta=await api.BuscarCobrancaParaEmissaoAsync(reference,default);
            Check(consulta.AusenciaCompleta && consulta.Encontrado is null,"Ausencia completa tipada");
            var created=await api.CriarCobrancaParaEmissaoAsync(registro,"cus_fixture",consulta,default);
            Check(created.Id=="pay_ficticio" && created.Status=="PENDING" && handler.Posts==1,"POST avulso estrito");
            await Reject(()=>api.CriarCobrancaParaEmissaoAsync(registro,"cus_fixture",consulta,default),"Recibo de ausencia consumido nao reenvia");
            Check(handler.Posts==1,"Sem repeticao do POST");
        }
        {
            using var handler = new Handler(); using var http = new HttpClient(handler);
            var person=Guid.NewGuid(); var clientRef="pvh-cliente-"+person.ToString("N");
            handler.Enqueue(EmptyList); handler.Enqueue(Customer("cus_fixture",clientRef));
            var api=new AsaasSandboxOperacoesClient(http,config);
            var obs=await api.BuscarClienteParaEmissaoAsync(person,default);
            var created=await api.CriarClienteParaEmissaoAsync(person,"Ficticio","00000000000",obs,default);
            using var body=JsonDocument.Parse(handler.PostBody!);
            Check(created.Id=="cus_fixture" && body.RootElement.GetProperty("notificationDisabled").GetBoolean(),
                "Cliente avulso com notificacoes desativadas");
            await Reject(()=>api.CriarClienteParaEmissaoAsync(person,"Ficticio","00000000000",obs,default),
                "Recibo de cliente consumido nao reenvia");
        }
        foreach(var response in new[] {
            Payment("pay_ficticio",reference,"PENDING",1m,"cus_fixture","PIX"),
            Payment("pay_ficticio",reference,"PENDING",89.90m,"cus_wrong","PIX"),
            Payment("pay_ficticio",reference,"PENDING",89.90m,"cus_fixture","BOLETO"),
            Payment("pay_ficticio",reference,"RECEIVED",89.90m,"cus_fixture","PIX"),
            Payment("pay_ficticio",reference,"PENDING",89.90m,"cus_fixture","PIX").Replace("\"deleted\":false","\"deleted\":true") })
        {
            using var handler=new Handler(); using var http=new HttpClient(handler);
            handler.Enqueue(EmptyList); handler.Enqueue(response);
            var api=new AsaasSandboxOperacoesClient(http,config);
            var obs=await api.BuscarCobrancaParaEmissaoAsync(reference,default);
            await Reject(()=>api.CriarCobrancaParaEmissaoAsync(registro,"cus_fixture",obs,default),"POST divergente nao retorna recibo valido");
            await Reject(()=>api.CriarCobrancaParaEmissaoAsync(registro,"cus_fixture",obs,default),"POST divergente nao repete");
            Check(handler.Posts==1,"Resultado incerto nao reenvia");
        }
        {
            using var handler=new Handler {AccountJson=AsaasSandboxFinanceiroStrictTests.AccountJson.Replace("account_fixture","account_other")};
            using var http=new HttpClient(handler);
            await Reject(()=>new AsaasSandboxOperacoesClient(http,config).BuscarCobrancaParaEmissaoAsync(reference,default),"Conta divergente impede busca");
            Check(handler.Gets==0 && handler.Posts==0,"Conta divergente sem outros efeitos");
        }
    }

    public static async Task RunSql()
    {
        var database="PVHSAUDE_AsaasEmissaoStrict_"+Guid.NewGuid().ToString("N");
        var options=new DbContextOptionsBuilder<Context>().UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database="+database+
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db=new Context(options,null!);
        var config=Settings();
        var plano=new Plano("Plano sintetico",null,89.90m,Periodicidade.Mensal,null);
        var due=DateTime.UtcNow.Date.AddDays(5);
        static string Cus(Guid id)=>"cus_"+id.ToString("N");
        async Task<Guid> Reserve(string meio)
        {
            var intencao=new IntencaoVenda("Ficticio","fixture@example.invalid","","00000000000",plano.Id,plano.Nome,plano.Valor,0,"","");
            var cliente=new AsaasClienteVinculo(null,intencao.Id); cliente.VincularCliente(Cus(intencao.Id));
            db.AddRange(intencao,cliente); await db.SaveChangesAsync();
            await using var ctx=new Context(options,null!);
            return (await new AsaasCobrancaReservaStore(ctx).ReservarAsync(intencao.Id,null,intencao.Id,89.90m,due,meio,default)).SolicitacaoId;
        }
        Task<AsaasCobrancaVinculo> State(Guid id)=>db.AsaasCobrancas.AsNoTracking().SingleAsync(x=>x.SolicitacaoId==id);
        async Task<AsaasCobrancaResumo?> Process(Guid id,Handler handler,string? customer=null)
        {
            using var http=new HttpClient(handler,false); await using var ctx=new Context(options,null!);
            return await new AsaasCobrancaOrquestrador(new(ctx),new AsaasSandboxOperacoesClient(http,config),config).ProcessarAsync(id,customer ?? Cus(id),default);
        }
        try
        {
            await db.Database.MigrateAsync(); await AsaasSandboxFinanceiroStrictTests.Mark(db); db.Add(plano); await db.SaveChangesAsync();
            var id=await Reserve("PIX"); var r="pvh-"+id.ToString("N");
            using(var handler=new Handler())
            {
                await Reject(()=>Process(id,handler,"cus_other"),"Cliente sem vinculo impede preparar cobranca");
                Check(handler.Posts==0 && (await State(id)).Estado=="Pendente","Cliente divergente nao consome tentativa");
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={Guid.NewGuid()} WHERE Id=1");
                await Reject(()=>Process(id,handler),"Marcador divergente antes de emissao");
                Check(handler.AccountGets==0 && (await State(id)).Estado=="Pendente","Marcador divergente nao acessa HTTP");
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={AsaasSandboxFinanceiroStrictTests.AccountIdentity} WHERE Id=1");
                handler.Enqueue("{\"data\":[]}");
                await Reject(()=>Process(id,handler),"Listagem incompleta nao autoriza POST");
                Check(handler.Posts==0 && (await State(id)).Estado=="ReconciliacaoPendente","Tentativa duravel sem POST");
                handler.Enqueue(EmptyList);
                Check(await Process(id,handler) is null && handler.Posts==0,"Ausencia posterior nao restaura primeiro envio");
                handler.Enqueue(AsaasSandboxFinanceiroStrictTests.List(Payment("pay_existente",r,"RECEIVED",89.90m,Cus(id),"PIX")));
                Check((await Process(id,handler))?.Id=="pay_existente" && handler.Posts==0 && (await State(id)).Estado=="Criada",
                    "Correspondencia unica recupera vinculo sem POST");
            }
            var timeout=await Reserve("BOLETO"); var timeoutRef="pvh-"+timeout.ToString("N");
            using(var handler=new Handler())
            {
                handler.Enqueue(EmptyList); handler.Enqueue(_=>Task.FromException<HttpResponseMessage>(new HttpRequestException("synthetic")));
                await Reject(()=>Process(timeout,handler),"Timeout POST conserva estado incerto");
                Check(handler.Posts==1 && (await State(timeout)).Estado=="ReconciliacaoPendente","POST incerto persistido");
                handler.Enqueue(EmptyList);
                Check(await Process(timeout,handler) is null && handler.Posts==1,"Timeout nunca repete POST");
                handler.Enqueue(AsaasSandboxFinanceiroStrictTests.List(Payment("pay_timeout",timeoutRef,"PENDING",89.90m,Cus(timeout),"BOLETO")));
                Check((await Process(timeout,handler))?.Id=="pay_timeout" && handler.Posts==1,"GET recupera resultado incerto");
            }
            var bad=await Reserve("CREDIT_CARD"); var badRef="pvh-"+bad.ToString("N");
            using(var handler=new Handler())
            {
                handler.Enqueue(EmptyList); handler.Enqueue(Payment("pay_bad",badRef,"PENDING",1m,Cus(bad),"CREDIT_CARD"));
                await Reject(()=>Process(bad,handler),"POST valor divergente nao vincula");
                Check((await State(bad)).CobrancaAsaasId is null && handler.Posts==1,"Divergencia deixa incerto");
            }
            Check(await db.AsaasBaixas.CountAsync()==0 && await db.Pagamentos.CountAsync()==0,"Sem baixa ou efeito real");
        }
        finally {await db.Database.EnsureDeletedAsync();}
    }
}