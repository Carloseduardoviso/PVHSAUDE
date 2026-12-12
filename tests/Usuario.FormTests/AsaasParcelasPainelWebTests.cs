using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Web.Areas.Administracao.Controllers;
using Web.Services;

internal static class AsaasParcelasPainelWebTests
{
    private static int checks;
    private static void Check(bool ok, string msg)
    {
        if (!ok) throw new Exception("FAIL: " + msg);
        checks++; Console.WriteLine("PASS: " + msg);
    }
    public static async Task Run()
    {
        var handler = new MockApi();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api/") };
        var controller = new AsaasParcelasController(new AsaasWebhookMonitoramentoApiClient(http))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var id = Guid.NewGuid();
        ClaimsPrincipal Principal(string role, bool financeiro) =>
            new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                new Claim(ClaimTypes.Role, role) }.Concat(
                financeiro ? new[] { new Claim(AcessoMenu.Claim, "Financeiro") } : []), "Teste"));
        controller.HttpContext.User = Principal("Comum", true);
        Check(await controller.Index(null) is ForbidResult,
            "Usuario comum nao acessa painel administrativo.");
        controller.HttpContext.User = Principal("Administrador", false);
        Check(await controller.Index(null) is ForbidResult,
            "Administrador sem Financeiro bloqueado.");
        controller.HttpContext.User = Principal("Administrador", true);
        Check(await controller.Index("Outro") is BadRequestResult,
            "Filtro desconhecido rejeitado.");
        Check(await controller.Index(null, 0) is BadRequestResult,
            "Paginacao zero rejeitada.");
        Check(await controller.Index(null, 1001) is BadRequestResult,
            "Paginacao muito alta rejeitada.");
        Check(handler.Calls == 0, "Filtros nao autorizados nao consultam API.");
        handler.Code = HttpStatusCode.ServiceUnavailable;
        Check(await controller.Index(null) is ViewResult {
            Model: AsaasParcelasPainelVm { Painel: null, Mensagem: not null }
        }, "Api desabilitada exibe mensagem e nenhum dado financeiro.");
        handler.Code = HttpStatusCode.OK;
        Check(await controller.Index("Pendente", 2) is ViewResult {
            Model: AsaasParcelasPainelVm { Estado: "Pendente", Painel: not null }
        }, "Painel exibe dados paginados de metadados.");
        Check(handler.LastUri?.Query.Contains("estado=Pendente") == true &&
            handler.LastUri.Query.Contains("pagina=2"),
            "Filtro e paginacao enviados ao endpoint de monitoramento.");
        handler.Code = HttpStatusCode.Forbidden;
        Check(await controller.Index(null) is ForbidResult,
            "Proibicao do backend e respeitada.");
        handler.Code = HttpStatusCode.Unauthorized;
        Check(await controller.Index(null) is ChallengeResult,
            "Sessao invalida desencadeia novo login.");
        Check(handler.Calls == 4, "Consultas HTTP sao exclusivamente GET.");
        Console.WriteLine($"Painel Asaas parcelas Web: {checks} verificacoes.");
    }
    private sealed class MockApi : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public HttpStatusCode Code { get; set; } = HttpStatusCode.ServiceUnavailable;
        public Uri? LastUri { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method != HttpMethod.Get)
                throw new Exception("Painel tentou executar operacao HTTP de escrita.");
            Calls++; LastUri = request.RequestUri;
            var payload = """{"pendentes":2,"reservados":0,"concluidos":1,"falhasDefinitivas":0,"reservasVencidas":0,"auditados":1,"estado":"Pendente","pagina":2,"temProximaPagina":false,"eventos":[]}""";
            return Task.FromResult(new HttpResponseMessage(Code) {
                Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }
}
