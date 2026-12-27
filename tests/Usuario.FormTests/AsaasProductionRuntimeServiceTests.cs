using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionRuntimeServiceTests
{
    public static async Task Run()
    {
        void Check(bool ok,string label)
        { if(!ok) throw new Exception("FAIL: "+label); Console.WriteLine("PASS: "+label); }
        var name="PVHSAUDE_AsaasProductionTeste_"+Guid.NewGuid().ToString("N");
        var options=new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database="+name+";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var dbId=Guid.NewGuid(); var conta=Guid.NewGuid();
        Context Open()=>new(options,null!);
        await using var fixture=Open();
        var cfg=AsaasProductionEmissaoEnsaioTests.Config(dbId,conta,optIn:false);
        cfg["Asaas:Production:RuntimeValidationEnabled"]="true";
        cfg["Asaas:Production:RemoteAccountId"]="account_synthetic";
        cfg["Asaas:Production:DatabaseServer"]=@"(localdb)\MSSQLLocalDB";
        cfg["Asaas:Production:DatabaseName"]=name;
        string pagamento="pay_synthetic";
        var req=Guid.NewGuid(); var remote=new Remote(req,"cus_synthetic",pagamento);
        var plano=new Plano("Plano ficticio",null,89.90m,Periodicidade.Mensal,null);
        var adesao=new IntencaoVenda("Sintetico","sintetico@example.invalid","","00000000000",plano.Id,plano.Nome,89.90m,0,"","");
        var vinculo=AsaasClienteVinculo.CriarParaAmbiente("Production",null,adesao.Id);
        vinculo.VincularCliente(remote.Customer);
                Task<int> Count(string table)=>table switch
        {
            "AsaasProductionEvento"=>fixture.AsaasProductionEventos.CountAsync(),
            "AsaasProductionFila"=>fixture.AsaasProductionFilas.CountAsync(),
            "AsaasProductionDecisao"=>fixture.AsaasProductionDecisoes.CountAsync(),
            "AsaasProductionLedger"=>fixture.AsaasProductionLedgers.CountAsync(),
            _=>throw new ArgumentException("Fixture table fora da lista.")
        };
        string Body(string id,string tipo="PAYMENT_RECEIVED")=>JsonSerializer.Serialize(new { id, @event=tipo,payment=new {id=pagamento}});
        HttpRequest Request(string json,string token=AsaasProductionWebhookEnsaioTests.Token)
        {
            var request=new DefaultHttpContext().Request; request.Method="POST"; request.ContentType="application/json";
            request.Headers["asaas-access-token"]=token; request.Body=new MemoryStream(Encoding.UTF8.GetBytes(json)); request.ContentLength=request.Body.Length;
            return request;
        }
        try
        {
            // No-GO controller: neither context nor handler is opened.
            var disabled=new AsaasProductionRuntimeService(new ConfigurationBuilder().Build(),options,null!);
            var controller=new AsaasProductionWebhookController(disabled) { ControllerContext=new ControllerContext {HttpContext=new DefaultHttpContext()} };
            var response=await controller.Receber(default);
            Check(response is StatusCodeResult {StatusCode:503},"Rota Production default-off");
            await fixture.Database.MigrateAsync();
            await fixture.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.AsaasAmbienteBanco (Id,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade) VALUES (1,{"Production"},{dbId},{conta})");
            fixture.AddRange(plano,adesao,vinculo); await fixture.SaveChangesAsync();
            var service=AsaasProductionRuntimeService.CriarValidacao(cfg,Open,()=>new Handler(remote));
            var result=await service.EmitirAdesaoAsync(req,adesao.Id,89.90m,new DateTime(2027,1,15),"PIX",default);
            Check(result.PagamentoId==pagamento && result.Estado=="Criada" && remote.Posts==1,"Runtime reserva/ticket/POST/vinculo Production");
            var replay=await service.EmitirAdesaoAsync(req,adesao.Id,89.90m,new DateTime(2027,1,15),"PIX",default);
            Check(replay.PagamentoId==pagamento && remote.Posts==1,"Replay persistido nao reenvia");
            Check(await service.ReceberAsync(Request(Body("evt_runtime"),"wrong"),default)==401,"Webhook Production token invalido");
            Check(await Count("AsaasProductionEvento")==0,"Token invalido sem recibo");
            Check(await service.ReceberAsync(Request(Body("evt_runtime")),default)==200 &&
                await Count("AsaasProductionEvento")==1 && await Count("AsaasProductionFila")==1,"HTTP 200 somente apos recibo e fila duraveis");
            Check(await service.ReceberAsync(Request(Body("evt_runtime")),default)==200 &&
                await Count("AsaasProductionEvento")==1 && await Count("AsaasProductionFila")==1,"Reentrega idempotente");
            Check(await service.ReceberAsync(Request(Body("evt_runtime","PAYMENT_CONFIRMED")),default)==409,"Mesmo ID com payload diferente bloqueado");
            var processed=await service.ProcessarUmAsync(default);
            Check(processed==AsaasProductionWorkerResultado.Pendente && await Count("AsaasProductionDecisao")==1 &&
                await Count("AsaasProductionLedger")==0,"Worker runtime reserva e consulta autenticada, sem conclusao antes de efeito");
            Check(remote.EventGets==1 && !await fixture.AsaasBaixas.AnyAsync() && !await fixture.Pagamentos.AnyAsync(),
                "Consulta evento sem baixa indevida");
            cfg["Asaas:Production:RuntimeValidationEnabled"]="false";
            Check(await service.ReceberAsync(Request(Body("evt_disabled")),default)==503 &&
                await Count("AsaasProductionEvento")==1,"Desabilitar scope bloqueia recepcao");
        }
        finally { await fixture.Database.EnsureDeletedAsync(); }
    }

    private sealed class Remote(Guid reserva,string customer,string pagamento)
    {
        public string Customer=>customer;
        public int Posts; public int EventGets;
        public string Status="PENDING";
        public string Account=>"""{"id":"account_synthetic","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}""";
        public string Payment()=>JsonSerializer.Serialize(new {id=pagamento,externalReference="pvh-"+reserva.ToString("N"),
            customer,billingType="PIX",value=89.90m,deleted=false,status=Status,invoiceUrl="https://www.asaas.com/i/fatura-ficticia"});
    }
    private sealed class Handler(Remote remote):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(request.RequestUri?.Host!="api.asaas.com" || request.RequestUri.Scheme!="https" ||
                !request.Headers.TryGetValues("access_token",out var keys) || keys.Single()!="$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET")
                throw new Exception("FAIL: HTTP scope ficticio");
            var path=request.RequestUri.AbsolutePath;
            string json;
            if(request.Method==HttpMethod.Get && path=="/v3/myAccount/status/") json=remote.Account;
            else if(request.Method==HttpMethod.Get && path=="/v3/payments")
                json="""{"object":"list","hasMore":false,"limit":2,"offset":0,"totalCount":0,"data":[]}""";
            else if(request.Method==HttpMethod.Post && path=="/v3/payments") {remote.Posts++; json=remote.Payment();}
            else if(request.Method==HttpMethod.Get && path.StartsWith("/v3/payments/pay_",StringComparison.Ordinal))
            {remote.EventGets++; remote.Status="RECEIVED";json=remote.Payment();}
            else throw new Exception("FAIL: metodo ou rota inesperado");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")});
        }
    }
}