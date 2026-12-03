using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.ViewModels;
using Web.Services;
using FinanceiroWeb = PVHSAUDE.Web.Areas.Administracao.Controllers;

public static class FinanceiroAdministrativoTests
{
    public static async Task Run()
    {
        var transport=new TransportFinanceiro();
        using var http=new HttpClient(transport){BaseAddress=new Uri("http://teste.invalid/")};
        var api=new FinanceiroApiClient(http);
        var controller=new FinanceiroWeb.FinanceiroController(api);
        controller.ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.Role,"Administrador"),new Claim(AcessoMenu.Claim,"Financeiro")},"teste"))}};
        var id=Guid.NewGuid();var inicio=new DateTime(2026,12,1);var fim=inicio.AddDays(30);var ct=CancellationToken.None;
        int total=0;
        void Check(bool ok,string nome){if(!ok)throw new Exception(nome);total++;Console.WriteLine("PASS "+nome);}
        var painel=await controller.Index(inicio,fim,ct) as ViewResult;
        Check(painel?.Model is FinanceiroWeb.PainelFinanceiroVm vm && vm.Erro==null,"Painel carrega indicadores");
        Check(transport.Paths.Count==3,"Painel consulta tres recursos");
        Check(await controller.Mensalidades(inicio,fim,null,id,ct) is ViewResult,"Consulta mensalidades");
        Check(transport.Paths.Last().Contains(id.ToString()),"Filtro beneficiario encaminhado");
        Check(await controller.Historico(id,inicio,fim,ct) is ViewResult,"Historico financeiro");
        Check(await controller.ExportarInadimplencia(ct) is FileContentResult f && System.Text.Encoding.UTF8.GetString(f.FileContents).Contains("'=TESTE"),"CSV neutraliza formula");
        await api.CriarContratoAsync(new(){BeneficiarioId=id,Numero="TESTE",DataContratacao=inicio,PrimeiroVencimento=inicio},ct);
        Check(transport.Paths.Last()=="POST /api/financeiro/contratos","Criacao contrato");
        await api.GerarMensalidadeAsync(id,1,ct);
        Check(transport.Paths.Last().EndsWith("/mensalidades"),"Geracao individual");
        await api.GerarLoteAsync(id,fim,ct);
        Check(transport.Paths.Last().EndsWith("/lote"),"Geracao lote");
        await api.RegistrarPagamentoAsync(id,id,new(){SolicitacaoId=id,Valor=50,DataPagamento=inicio,FormaPagamento="PIX"},ct);
        Check(transport.Body.Contains(id.ToString()) && transport.Body.Contains("50"),"Pagamento encaminha identificador e valor");
        await api.EstornarPagamentoAsync(id,id,id,"Teste",ct);
        Check(transport.Paths.Last().EndsWith("/estorno") && transport.Body.Contains("Teste"),"Estorno encaminhado");
        await api.CancelarCobrancaAsync(id,id,"Teste",ct);
        Check(transport.Paths.Last().EndsWith("/cancelamento"),"Cancelamento encaminhado");
        foreach(var (data,esperado) in new[]{(new DateTime(2026,12,15),new DateTime(2026,12,31)),(new DateTime(2028,2,10),new DateTime(2028,2,29)),(new DateTime(9999,12,1),new DateTime(9999,12,31))})
        {
            var periodo=await controller.Index(data,null,ct) as ViewResult;
            Check(periodo?.Model is FinanceiroWeb.PainelFinanceiroVm modelo && modelo.Fim==esperado && modelo.Erro==null,"Filtro: fim do mes "+data.ToString("yyyy-MM-dd"));
        }
        transport.Falhar=true;
        Check((await controller.Index(inicio,fim,ct) as ViewResult)?.Model is FinanceiroWeb.PainelFinanceiroVm erro && erro.Erro!=null,"Falha API sinalizada no painel");
        Console.WriteLine("TOTAL ADMINISTRATIVO: "+total);
    }
    private sealed class TransportFinanceiro:HttpMessageHandler
    {
        public List<string> Paths {get;}=[];
        public string Body="";
        public bool Falhar;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct)
        {
            Paths.Add(r.Method+" "+r.RequestUri!.PathAndQuery);
            if(r.Content!=null)Body=await r.Content.ReadAsStringAsync(ct);
            if(Falhar)return new(HttpStatusCode.ServiceUnavailable);
            var path=r.RequestUri.AbsolutePath;
            object dados=path.EndsWith("/indicadores")?new IndicadoresFinanceirosVm(100,50,50,50,0,0,1,1,100):
                path.EndsWith("/inadimplencia")?new[]{new BeneficiarioInadimplenciaVm(Guid.NewGuid(),"=TESTE",1,50,new DateTime(2026,12,1),2)}:
                path.EndsWith("/historico")?new HistoricoFinanceiroVm(Guid.NewGuid(),[],[]):Array.Empty<object>();
            return new(HttpStatusCode.OK){Content=JsonContent.Create(dados)};
        }
    }
}
