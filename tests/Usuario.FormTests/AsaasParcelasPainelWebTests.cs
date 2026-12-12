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
        var controller = new AsaasParcelasController(new AsaasWebhookMonitoramentoApiClient(http),
            new AsaasParcelasDetalheApiClient(http))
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
        controller.HttpContext.User = Principal("Comum", true);
        Check(await controller.Detalhes(Guid.NewGuid()) is ForbidResult,
            "Detalhes bloqueiam operador nao administrador.");
        controller.HttpContext.User = Principal("Administrador", true);
        Check(await controller.Detalhes(Guid.Empty) is BadRequestResult,
            "Detalhes rejeitam GUID vazio sem chamar API.");
        handler.Code = HttpStatusCode.ServiceUnavailable;
        Check(await controller.Detalhes(Guid.NewGuid()) is ViewResult {
            Model: AsaasParcelasDetalhePaginaVm { Detalhe: null, Mensagem: not null }
        }, "Detalhes nao exibem dados quando Sandbox esta bloqueado.");
        handler.Code = HttpStatusCode.NotFound;
        Check(await controller.Detalhes(Guid.NewGuid()) is NotFoundResult,
            "Detalhes respeitam agrupamento desconhecido.");
        handler.Code = HttpStatusCode.OK;
        Check(await controller.Detalhes(Guid.NewGuid()) is ViewResult {
            Model: AsaasParcelasDetalhePaginaVm { Detalhe: not null }
        }, "Detalhes exibem registro financeiro sem escrita.");
        Check(handler.Calls == 7, "Somente GET permitido, inclusive para consulta detalhada.");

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
            var payload = request.RequestUri!.AbsolutePath.Contains("/admin/parcelas/", StringComparison.Ordinal)
                ? """{"vinculoId":"f7c16a5d-05ae-409a-9fd5-3d8d9992bdc1","quantidadeParcelas":3,"valorOriginal":100,"valorTotal":100,"estadoCobranca":"Criada","parcelasRegistradas":3,"parcelasRecebidas":1,"valorRecebido":33.33,"parcelasEstornadas":0,"parcelasEmChargeback":0,"todasRecebidas":false,"ledgerCompleto":true,"parcelas":[{"numero":1,"valor":33.33,"estado":"Recebida","criadoEmUtc":"2026-12-12T12:00:00Z","confirmadoEmUtc":"2026-12-12T13:00:00Z","estornadoEmUtc":null,"chargebackEmUtc":null}]}"""
                : """{"pendentes":2,"reservados":0,"concluidos":1,"falhasDefinitivas":0,"reservasVencidas":0,"auditados":1,"estado":"Pendente","pagina":2,"temProximaPagina":false,"eventos":[]}""";
            return Task.FromResult(new HttpResponseMessage(Code) {
                Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }
}
