using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Web.Controllers;
using Web.Services;

internal static class AsaasProductionUiTests
{
    public static async Task Run()
    {
        void Check(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);Console.WriteLine("PASS: "+label);}
        const string prod="https://www.asaas.com/i/fatura_ficticia";
        const string sandbox="https://sandbox.asaas.com/i/fatura_ficticia";
        foreach(var meio in new[]{"PIX","BOLETO","CREDIT_CARD"})
            Check(AsaasCheckoutUiPolicy.UrlSegura("Production","Production",prod,meio)==prod,"Link Production oficial "+meio);
        Check(AsaasCheckoutUiPolicy.UrlSegura("Production","Production","https://asaas.com/i/fatura-ficticia","PIX")!=null,"Host alternativo oficial");
        Check(AsaasCheckoutUiPolicy.UrlSegura("Sandbox","Sandbox",sandbox,"CREDIT_CARD")!=null,"Sandbox preservado");
        foreach(var item in new[]{("Production","Sandbox",prod),("Sandbox","Production",sandbox),("Production","Production",sandbox),
            ("Sandbox","Sandbox",prod),("Unknown","Unknown",prod),("Production",null,prod),("Production","Production","https://www.asaas.com.evil.invalid/i/fatura"),
            ("Production","Production","https://www.asaas.com:443/i/fatura"),("Production","Production","https://user@www.asaas.com/i/fatura"),
            ("Production","Production","https://www.asaas.com/i/fatura?redirect=x"),("Production","Production","https://www.asaas.com/i/fatura#frag"),
            ("Production","Production","https://www.asaas.com/i/fatura%2Fteste"),("Production","Production","https://www.asaas.com/i/../fatura"),
            ("Production","Production","http://www.asaas.com/i/fatura")})
            Check(AsaasCheckoutUiPolicy.UrlSegura(item.Item1,item.Item2,item.Item3,"PIX") is null,"Ambiente/URL invalido bloqueado");
        var fake=new Fake();
        using var http=new HttpClient(fake){BaseAddress=new Uri("https://api-local.invalid/")};
        var client=new IntencaoVendaApiClient(http);
        Check(await client.CheckoutDisponivelAsync(default,"Production"),"API habilitada com ambiente exato");
        fake.Ambiente="Sandbox";
        Check(!await client.CheckoutDisponivelAsync(default,"Production"),"Disponibilidade cruzada negada");
        fake.Ambiente=null;
        Check(!await client.CheckoutDisponivelAsync(default,"Production"),"API sem ambiente negada");
        fake.Ambiente="Production";
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Asaas:Environment"]="Production", ["Asaas:Production:RuntimeEnabled"]="true",
            ["Asaas:Production:OperationalPublicCheckoutEnabled"]="true"}).Build();
        var controller=new CarteirinhaController(null!,client,config){ControllerContext=new ControllerContext {HttpContext=new DefaultHttpContext()}};
        controller.Request.Headers["X-Checkout-Environment"]="Sandbox";
        var before=fake.Calls;
        Check(await controller.ConsultarCheckout(new string('A',64),default) is NotFoundResult && fake.Calls==before,
            "Web bloqueia pagina de ambiente diferente antes de GET");
        controller.Request.Headers["X-Checkout-Environment"]="Production";
        Check(await controller.ConsultarCheckout(new string('A',64),default) is OkObjectResult,"Web aceita GET checkout Production explicito");
        Check(fake.UltimoHeader=="Production","Web transporta ambiente explicitamente para API");
        fake.RespostaAmbiente="Sandbox";fake.Url=prod;
        Check(await controller.ConsultarCheckout(new string('A',64),default) is NotFoundResult,"DTO ambiente divergente nao e publicado");
        fake.RespostaAmbiente="Production";fake.Url="https://evil.invalid/i/fatura";
        var invalid=await controller.ConsultarCheckout(new string('A',64),default);
        Check(invalid is NotFoundResult || (invalid is OkObjectResult {Value:IntencaoVendaApiClient.CheckoutSituacao c}&&c.UrlPagamento is null),
            "DTO URL maliciosa nao e publicada");
        Check(await controller.CotarParcelamento(Guid.NewGuid(),default) is NotFoundResult,"Production UI nao oferece parcelas");
        config["Asaas:Production:RuntimeEnabled"]="false"; before=fake.Calls;
        Check(await controller.ConsultarCheckout(new string('A',64),default) is NotFoundResult&&fake.Calls==before,
            "Web Production gate default-off");
    }
    private sealed class Fake:HttpMessageHandler
    {
        internal string? Ambiente="Production",RespostaAmbiente="Production",Url="https://www.asaas.com/i/fatura_ficticia",UltimoHeader;
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Calls++;
            if(req.Method!=HttpMethod.Get||req.RequestUri?.Host!="api-local.invalid")throw new Exception("FAIL: HTTP fake inseguro");
            object body;
            if(req.RequestUri.AbsolutePath.EndsWith("/disponibilidade",StringComparison.Ordinal))
                body=new{habilitado=true,ambienteAsaas=Ambiente};
            else
            {
                UltimoHeader=req.Headers.TryGetValues("X-Checkout-Environment",out var h)?h.Single():null;
                body=new{status="AguardandoPagamento",valor=10m,urlPagamento=Url,meio="PIX",ambienteAsaas=RespostaAmbiente};
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(body),Encoding.UTF8,"application/json")});
        }
    }
}