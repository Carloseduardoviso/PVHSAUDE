using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using ApiFinanceiro = PVHSAUDE.Api.Controllers;
using WebFinanceiro = PVHSAUDE.Web.Areas.Administracao.Controllers.FinanceiroController;

public static class FinanceiroSegurancaTests
{
    public static async Task Run()
    {
        int total=0;
        void Check(bool ok,string nome){if(!ok)throw new Exception(nome);total++;Console.WriteLine("PASS "+nome);}
        var api=new ApiFinanceiro.FinanceiroController(null!,null!,null!,null!,null!);
        var web=new WebFinanceiro(null!);
        var id=Guid.NewGuid();
        var ct=CancellationToken.None;
        foreach(var role in new[]{"Beneficiario","Credenciado","Comum","Gestor","Administrador"})
        {
            foreach(var menu in new[]{false,true})
            {
                var claims=new List<Claim>{new(ClaimTypes.Role,role)};
                if(menu)claims.Add(new(AcessoMenu.Claim,"Financeiro"));
                var principal=new ClaimsPrincipal(new ClaimsIdentity(claims,"teste"));
                api.ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=principal}};
                web.ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=principal}};
                var admin=AcessoFinanceiro.PodeExecutar(principal,OperacaoFinanceira.EstornarPagamento);
                var operador=AcessoFinanceiro.PodeExecutar(principal,OperacaoFinanceira.RegistrarPagamento);
                Check((await api.RegistrarPagamento(id,id,new(),ct)) is UnauthorizedResult == operador,role+"/"+menu+" pagamento sem identificador");
                Check((await api.EstornarPagamento(id,id,id,new(),ct)) is UnauthorizedResult == admin,role+"/"+menu+" estorno sem identificador");
                Check((await api.CancelarCobranca(id,id,new(),ct)) is UnauthorizedResult == admin,role+"/"+menu+" cancelamento sem identificador");
                Check((await web.EstornarPagamento(id,id,id,id,default,default,"",false,ct)) is BadRequestObjectResult == admin,role+"/"+menu+" estorno sem confirmacao");
                Check((await web.CancelarCobranca(id,id,id,default,default,"",false,ct)) is BadRequestObjectResult == admin,role+"/"+menu+" cancelamento sem confirmacao");
            }
        }
        foreach(var tipo in new[]{typeof(ApiFinanceiro.FinanceiroController),typeof(WebFinanceiro)})
        {
            Check(tipo.GetCustomAttribute<AuthorizeAttribute>() is not null,tipo.FullName+" autorizacao");
            Check(tipo.GetCustomAttribute<ResponseCacheAttribute>()?.NoStore==true,tipo.FullName+" sem cache");
            foreach(var metodo in tipo.GetMethods().Where(m=>m.GetCustomAttribute<HttpPostAttribute>()!=null))
            {
                Check(metodo.GetCustomAttribute<AllowAnonymousAttribute>()==null,metodo.Name+" nao anonimo");
                if(tipo==typeof(WebFinanceiro))Check(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()!=null,metodo.Name+" CSRF");
            }
        }
        Console.WriteLine("TOTAL SEGURANCA FINANCEIRA: "+total);
    }
}
