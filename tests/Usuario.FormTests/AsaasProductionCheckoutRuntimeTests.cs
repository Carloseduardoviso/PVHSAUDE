using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionCheckoutRuntimeTests
{
    public static async Task Run()
    {
        void Check(bool ok,string label)
        { if(!ok) throw new Exception("FAIL: "+label); Console.WriteLine("PASS: "+label); }
        async Task Reject(Func<Task> call,string label)
        {
            try{await call();}catch(Exception e)when(e is InvalidOperationException or ArgumentException or HttpRequestException)
            {Console.WriteLine("PASS: "+label);return;} throw new Exception("FAIL: "+label);
        }
        var nome="PVHSAUDE_AsaasProductionTeste_"+Guid.NewGuid().ToString("N");
        var options=new DbContextOptionsBuilder<Context>().UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database="+nome+
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        Context Open()=>new(options,null!);
        await using var fixture=Open();
        var identity=Guid.NewGuid();var conta=Guid.NewGuid();
        var cfg=AsaasProductionEmissaoEnsaioTests.Config(identity,conta,optIn:false);
        cfg["Asaas:Production:RuntimeValidationEnabled"]="true";
        cfg["Asaas:Production:RemoteAccountId"]="account_synthetic";
        cfg["Asaas:Production:DatabaseServer"]=@"(localdb)\MSSQLLocalDB";
        cfg["Asaas:Production:DatabaseName"]=nome;
        var state=new Remote();
        var runtime=AsaasProductionRuntimeService.CriarValidacao(cfg,Open,()=>new Handler(state));
        async Task<T> Publico<T>(Func<AsaasCheckoutPublicoService,Task<T>> f)
        {
            await using var ctx=Open();
            return await f(new AsaasCheckoutPublicoService(ctx,null!,null!,cfg,runtime:runtime));
        }
        async Task<T> Mensal<T>(Func<AsaasMensalidadeCheckoutService,Task<T>> f)
        {
            await using var ctx=Open();
            return await f(new AsaasMensalidadeCheckoutService(ctx,null!,null!,cfg,runtime:runtime));
        }
        async Task<AsaasSegundaViaBeneficiarioVm?> Via(Guid user,Guid id)
        {
            await using var ctx=Open();
            return await new AsaasSegundaViaBeneficiarioService(ctx,null!,cfg,runtime:runtime).ConsultarAsync(user,id,default);
        }
        string Token()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var plano=new Plano("Plano ficticio",null,89.90m,Periodicidade.Mensal,null);
        IntencaoVendaEntradaVm Pedido(string nome)=>new(){Nome=nome,Email="teste@example.invalid",Telefone="00000000000",
            Cpf="529.982.247-25",DataNascimento=new DateTime(1995,3,12),PlanoId=plano.Id,QuantidadeDependentes=0,Endereco="Endereco ficticio",Dependentes="[]"};
        async Task Criar(string token,string cliente)=>Check((await Publico(x=>x.CriarAsync(token,Pedido(cliente),default))).Token==token,"Token e pedido persistidos sob marcador");
        try
        {
            await fixture.Database.MigrateAsync();
            await fixture.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.AsaasAmbienteBanco (Id,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade) VALUES (1,{"Production"},{identity},{conta})");
            fixture.Planos.Add(plano);await fixture.SaveChangesAsync();
            var token=Token(); await Criar(token,"Ficticio titular");
            Check(await Publico(x=>x.ConsultarAsync(Token(),default)) is null && state.Calls==0,"Token estranho sem acesso HTTP");
            await Reject(()=>Publico(x=>x.EmitirAsync(token,"CREDIT_CARD",default,2,100m,"fake")),"Parcelamento Production bloqueado");
            var emitted=await Publico(x=>x.EmitirAsync(token,"CREDIT_CARD",default));
            Check(emitted?.UrlPagamento=="https://www.asaas.com/i/fatura-ficticia" && emitted.Meio=="CREDIT_CARD" && emitted.AmbienteAsaas=="Production" &&
                state.ClientPosts==1 && state.PaymentPosts==1 && state.PaymentGets==1,"Checkout publico novo cliente e cartao hospedado revalidado por GET");
            Check(await fixture.AsaasClientes.AsNoTracking().CountAsync(x=>x.AmbienteAsaas=="Production")==1,"Novo cliente Production persistido");
            var replay=await Publico(x=>x.EmitirAsync(token,"CREDIT_CARD",default));
            Check(replay?.UrlPagamento==emitted?.UrlPagamento && state.ClientPosts==1 && state.PaymentPosts==1,"Replay nao cria cliente nem pagamento");
            state.PaymentStatus="RECEIVED";
            Check((await Publico(x=>x.ConsultarAsync(token,default)))?.UrlPagamento is null,"Pagamento remoto recebido nao apresenta link reutilizavel");
            state.PaymentStatus="PENDING";
            var hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
            await fixture.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AcessoPublicoIntencao SET ExpiraEmUtc=DATEADD(second,-1,SYSUTCDATETIME()) WHERE TokenHash={hash}");
            var before=state.Calls;
            Check(await Publico(x=>x.ConsultarAsync(token,default)) is null && state.Calls==before,"Token expirado nao consulta link");
            var incerto=Token(); await Criar(incerto,"Ficticio incerto");
            state.FailCustomerAfterPost=true;
            await Reject(()=>Publico(x=>x.EmitirAsync(incerto,"PIX",default)),"Timeout apos criacao cliente mantem tentativa duravel");
            Check(state.ClientPosts==2 && state.PaymentPosts==1,"Sem pagamento apos cliente incerto");
            state.FailCustomerAfterPost=false;
            Check((await Publico(x=>x.EmitirAsync(incerto,"PIX",default)))?.Meio=="PIX" &&
                state.ClientPosts==2 && state.PaymentPosts==2,"Recovery cliente GET unico sem POST duplicado");
            var bad=Token();await Criar(bad,"Ficticio resposta divergente");
            state.WrongCustomerCpf=true;
            await Reject(()=>Publico(x=>x.EmitirAsync(bad,"BOLETO",default)),"Resposta cliente CPF divergente nao vincula");
            Check(state.ClientPosts==3 && state.PaymentPosts==2,"CPF divergente sem pagamento");
            state.WrongCustomerCpf=false;
            var titular=new Beneficiario("Titular ficticio","52998224725",new DateTime(1990,1,1),plano.Id,DateTime.UtcNow.Date,DateTime.UtcNow.Date.AddYears(1));
            titular.DefinirCodigo("R21/2027");
            var usuario=new Usuario{Role=Role.Beneficiario,Ativo=true,BeneficiarioId=titular.Id,CpfSolicitado=titular.Cpf,
                Email="usuario@example.invalid",EmailNormalizado="USUARIO@EXAMPLE.INVALID"};
            var contrato=new Contrato("TEST21",titular.Id,plano.Id,100m,Periodicidade.Mensal,DateTime.UtcNow.Date,DateTime.UtcNow.Date.AddDays(5));
            var mensalidade=new Mensalidade(contrato,1);
            fixture.AddRange(titular,usuario,contrato,mensalidade);await fixture.SaveChangesAsync();
            before=state.Calls;
            Check(await Mensal(x=>x.ConfirmarAsync(Guid.NewGuid(),mensalidade.Id,"BOLETO",default)) is null&&state.Calls==before,
                "Usuario fora da origem nao inicia cliente ou cobranca");
            Check((await Mensal(x=>x.ResumoAsync(usuario.Id,mensalidade.Id,default))) is {EmissaoHabilitada:true,AmbienteAsaas:"Production"},"Resumo autenticado Production");
            Check((await Mensal(x=>x.ConfirmarAsync(usuario.Id,mensalidade.Id,"BOLETO",default)))?.CobrancaExistente==true &&
                state.ClientPosts==4 && state.PaymentPosts==3,"Mensalidade cria cliente titular e boleto uma vez");
            Check((await Via(usuario.Id,mensalidade.Id)) is {UrlPagamento:"https://www.asaas.com/i/fatura-ficticia",AmbienteAsaas:"Production"},"Segunda via autenticada reconfirma GET");
            before=state.Calls;Check(await Via(Guid.NewGuid(),mensalidade.Id) is null && state.Calls==before,"Segunda via bloqueia outro usuario");
            var revogado=Token();await Criar(revogado,"Ficticio revogado");
            var hashRevogado=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(revogado)));
            state.AfterCustomerGet=async()=>{await fixture.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AcessoPublicoIntencao SET ExpiraEmUtc=DATEADD(second,-1,SYSUTCDATETIME()) WHERE TokenHash={hashRevogado}");};
            var posts=state.ClientPosts;
            await Reject(()=>Publico(x=>x.EmitirAsync(revogado,"PIX",default)),"Revogacao entre GET e POST cliente bloqueia");
            Check(state.ClientPosts==posts,"Revogacao sem POST cliente");
            cfg["Asaas:Production:RuntimeValidationEnabled"]="false";
            Check(await Publico(x=>Task.FromResult(x.Disponivel))==false,"Checkout Production default-off, nenhum HTTP real");
            Check(!await fixture.AsaasBaixas.AnyAsync()&&!await fixture.Pagamentos.AnyAsync(),"Emissao nao produz baixa");
        }
        finally{await fixture.Database.EnsureDeletedAsync();}
    }
    private sealed class Remote
    {
        public int Calls,ClientPosts,PaymentPosts,PaymentGets;
        public bool FailCustomerAfterPost,WrongCustomerCpf;
        public Func<Task>? AfterCustomerGet;
        public string PaymentStatus="PENDING";
        public Dictionary<string,object> Customers=new();
        public Dictionary<string,JsonElement> Payments=new();
    }
    private sealed class Handler(Remote state):HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            state.Calls++;
            if(request.RequestUri?.Host!="api.asaas.com"||request.RequestUri.Scheme!="https"||
                !request.Headers.TryGetValues("access_token",out var keys)||keys.Single()!="$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET")
                throw new Exception("FAIL: HTTP ficticio fora do escopo");
            var path=request.RequestUri.AbsolutePath;object response;
            if(request.Method==HttpMethod.Get&&path=="/v3/myAccount/status/")
                response=new {id="account_synthetic",commercialInfo="APPROVED",bankAccountInfo="APPROVED",documentation="APPROVED",general="APPROVED"};
            else if(request.Method==HttpMethod.Get&&(path is "/v3/customers" or "/v3/payments"))
            {
                var referencia=request.RequestUri.Query.TrimStart('?').Split('&').Single(x=>x.StartsWith("externalReference=",StringComparison.Ordinal)).Split('=')[1];
                object[] data=path=="/v3/customers"&&state.Customers.TryGetValue(referencia,out var cli)?new[]{cli}:
                    path=="/v3/payments"&&state.Payments.TryGetValue(referencia,out var pay)?new[]{(object)pay}:Array.Empty<object>();
                response=new {@object="list",hasMore=false,limit=2,offset=0,totalCount=data.Length,data};
                if(path=="/v3/customers"&&state.AfterCustomerGet is { } action){state.AfterCustomerGet=null;await action();}
            }
            else if(request.Method==HttpMethod.Post&&path=="/v3/customers")
            {
                using var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));var p=doc.RootElement;
                if(p.GetProperty("notificationDisabled").ValueKind!=JsonValueKind.True||p.EnumerateObject().Count()!=4)
                    throw new Exception("FAIL: payload cliente");
                var reference=p.GetProperty("externalReference").GetString()!;
                response=new{id="cus_"+Guid.NewGuid().ToString("N"),externalReference=reference,name=p.GetProperty("name").GetString(),
                    cpfCnpj=state.WrongCustomerCpf?"00000000000":p.GetProperty("cpfCnpj").GetString(),notificationDisabled=true,deleted=false};
                state.Customers.Add(reference,response);state.ClientPosts++;
                if(state.FailCustomerAfterPost)throw new HttpRequestException("synthetic");
            }
            else if(request.Method==HttpMethod.Post&&path=="/v3/payments")
            {
                using var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));var p=doc.RootElement;
                if(p.EnumerateObject().Count()!=5)throw new Exception("FAIL: payload avulso");
                var reference=p.GetProperty("externalReference").GetString()!;
                response=new{id="pay_"+Guid.NewGuid().ToString("N"),externalReference=reference,customer=p.GetProperty("customer").GetString(),
                    billingType=p.GetProperty("billingType").GetString(),value=p.GetProperty("value").GetDecimal(),dueDate=p.GetProperty("dueDate").GetString(),deleted=false,status="PENDING",
                    invoiceUrl="https://www.asaas.com/i/url-post-nao-publicar"};
                state.Payments.Add(reference,JsonSerializer.SerializeToElement(response));state.PaymentPosts++;
            }
            else if(request.Method==HttpMethod.Get&&path.StartsWith("/v3/payments/pay_",StringComparison.Ordinal))
            {
                state.PaymentGets++;var p=state.Payments.Values.Single(x=>"/v3/payments/"+x.GetProperty("id").GetString()==path);
                response=new{id=p.GetProperty("id").GetString(),externalReference=p.GetProperty("externalReference").GetString(),
                    customer=p.GetProperty("customer").GetString(),billingType=p.GetProperty("billingType").GetString(),value=p.GetProperty("value").GetDecimal(),
                    deleted=false,status=state.PaymentStatus,invoiceUrl="https://www.asaas.com/i/fatura-ficticia"};
            }
            else throw new Exception("FAIL: rota ficticia inesperada");
            return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(response),Encoding.UTF8,"application/json")};
        }
    }
}