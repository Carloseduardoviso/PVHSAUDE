using System.Security.Claims;
using System.Security.Cryptography;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;

internal static class AsaasParcelasAdminTests
{
    private static int checks;
    private static void Check(bool success, string message)
    {
        if (!success) throw new Exception("FAIL: " + message);
        Console.WriteLine("PASS: " + message); checks++;
    }
    public static async Task Run()
    {
        var dbName = "PVHSAUDE_ParcAdm_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + dbName +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Asaas:Enabled"] = "true",
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Sandbox:AllEventsInboxEnabled"] = "true",
            ["Asaas:Sandbox:QueueReservationEnabled"] = "true",
            ["Asaas:Sandbox:QueueRecoveryEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedInspectionEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedDecisionEnabled"] = "true",
            ["Asaas:Sandbox:InstallmentBridgeEnabled"] = "true",
            ["Asaas:Sandbox:InstallmentBridgeDecisionEnabled"] = "true",
            ["Asaas:Sandbox:AdminInstallmentReviewEnabled"] = "false",
            ["Asaas:WebhookAuthToken"] = "token-teste",
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"] =
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var inbox = new AsaasWebhookRecepcaoGenerica(db, config);
            var inspection = new AsaasWebhookInspecaoSupervisionada(db, config, inbox);
            var bridge = new AsaasWebhookParcelasPonteSupervisionada(db, config, inspection);
            var decision = new AsaasWebhookParcelasDecisaoSupervisionada(db, config, bridge);
            var client = new AsaasSandboxOperacoesClient(new HttpClient(new FakeHandler()), config);
            var reconciler = new AsaasParcelasConciliador(db, client, config);
            var pendencias = new AsaasParcelasPendenciasService(db, reconciler, config);
            var detalhes = new AsaasParcelasPainelConsultaService(db, config);
            var controller = new AsaasParcelasAdminController(decision, pendencias, config, detalhes,
                new AsaasParcelasElegibilidadeService(db, config),
                new AsaasParcelasRiscoCarteirinhaService(db, config,
                    new AsaasParcelasElegibilidadeService(db, config)),
                new AsaasParcelasVencimentosService(db, client, config));
            var http = new DefaultHttpContext();
            controller.ControllerContext = new ControllerContext { HttpContext = http };
            var userId = Guid.NewGuid();
            ClaimsPrincipal User(string role, bool menu, bool valid) =>
                new(new ClaimsIdentity(new [] {
                    new Claim(ClaimTypes.Role, role),
                    new Claim(ClaimTypes.NameIdentifier, valid ? userId.ToString() : "invalido")
                }.Concat(menu ? new[] { new Claim(AcessoMenu.Claim, "Financeiro") } :
                    Array.Empty<Claim>()), "Test"));
            var lease = new AsaasWebhookReservaAdminVm("evento-teste", Guid.NewGuid(),
                DateTime.SpecifyKind(DateTime.UtcNow.AddSeconds(30), DateTimeKind.Utc), 1);
            var request = new AsaasParcelasEncaminharAdminVm(lease, "Justificativa administrativa suficiente");
            http.User = User("Comum", true, true);
            Check(await controller.Encaminhar(request, default) is ForbidResult,
                "Operador comum nao pode encaminhar webhook de parcelas.");
            Check(await controller.ConciliarPendencias(new(Guid.NewGuid()), default) is ForbidResult,
                "Operador comum nao pode executar conciliacao.");
            Check(await controller.ConferirVencimentos(Guid.NewGuid(), default) is ForbidResult,
                "Operador comum nao pode consultar vencimentos remotos.");
            http.User = User("Administrador", false, true);
            Check(await controller.Encaminhar(request, default) is ForbidResult,
                "Administrador sem permissao Financeiro e bloqueado.");
            Check(await controller.ConferirVencimentos(Guid.NewGuid(), default) is ForbidResult,
                "Vencimentos exigem permissao Financeiro.");
            http.User = User("Administrador", true, false);
            Check(await controller.Encaminhar(request, default) is UnauthorizedResult,
                "Identidade administrativa sem GUID valido e rejeitada.");
            Check(await controller.ConferirVencimentos(Guid.NewGuid(), default) is UnauthorizedResult,
                "Vencimentos exigem identidade administrativa valida.");
            http.User = User("Administrador", true, true);
            Check(await controller.Encaminhar(request, default)
                is StatusCodeResult { StatusCode: 503 },
                "Endpoint de encaminhamento desabilitado por padrao.");
            Check(await controller.ConciliarPendencias(new(Guid.NewGuid()), default)
                is StatusCodeResult { StatusCode: 503 },
                "Endpoint de conciliacao desabilitado por padrao.");
            Check(await controller.ConferirVencimentos(Guid.NewGuid(), default)
                is StatusCodeResult { StatusCode: 503 },
                "Conferencia de vencimentos desabilitada por opt-in proprio.");
            config["Asaas:ApiKey"] = "$aact_hmlg_CHAVE_FICTICIA_SEM_ACESSO";
            config["Asaas:Parcelamento:DueDateReviewSandboxEnabled"] = "true";
            Check(await controller.ConferirVencimentos(Guid.Empty, default) is BadRequestResult,
                "Conferencia rejeita vinculo vazio.");
            Check(await controller.ConferirVencimentos(Guid.NewGuid(), default) is ConflictResult,
                "Conferencia nao inventa vencimentos para vinculo inexistente.");
            config["Asaas:Parcelamento:DueDateReviewSandboxEnabled"] = "false";
            Check(await controller.Detalhes(Guid.NewGuid(), default)
                is StatusCodeResult { StatusCode: 503 },
                "Consulta de parcelas bloqueada por opt-in independente.");
            Check(await controller.Elegibilidade(Guid.NewGuid(), default)
                is StatusCodeResult { StatusCode: 503 },
                "Elegibilidade de parcelas bloqueada por opt-in independente.");
            Check(await controller.RiscoCarteirinha(Guid.NewGuid(), default)
                is StatusCodeResult { StatusCode: 503 },
                "Previa de risco bloqueada por opt-in proprio.");
            config["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"] = "true";
            config["Asaas:Parcelamento:CardRiskPreviewSandboxEnabled"] = "true";
            Check(await controller.RiscoCarteirinha(Guid.Empty, default) is BadRequestResult,
                "Previa de risco rejeita GUID vazio.");
            Check(await controller.RiscoCarteirinha(Guid.NewGuid(), default) is NotFoundResult,
                "Previa de risco nao inventa situacao de carteirinha.");
            config["Asaas:Parcelamento:CardRiskPreviewSandboxEnabled"] = "false";
            config["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"] = "false";
            config["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"] = "true";
            Check(await controller.Elegibilidade(Guid.Empty, default) is BadRequestResult,
                "Elegibilidade rejeita GUID vazio.");
            Check(await controller.Elegibilidade(Guid.NewGuid(), default) is NotFoundResult,
                "Elegibilidade nao inventa contrato ou quitacao.");
            config["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"] = "false";
            config["Asaas:Sandbox:AdminInstallmentReadEnabled"] = "true";
            Check(await controller.Detalhes(Guid.Empty, default) is BadRequestResult,
                "Detalhes rejeitam vinculo vazio.");
            Check(await controller.Detalhes(Guid.NewGuid(), default) is NotFoundResult,
                "Detalhes nao inventam parcelamento inexistente.");
            config["Asaas:Sandbox:AdminInstallmentReadEnabled"] = "false";


            config["Asaas:Sandbox:AdminInstallmentReviewEnabled"] = "true";
            Check(await controller.Encaminhar(null, default) is BadRequestResult,
                "Body ausente e rejeitado.");
            Check(await controller.Encaminhar(request with { Justificativa = "curto" }, default)
                is BadRequestResult, "Justificativa curta e rejeitada.");
            Check(await controller.Encaminhar(request with { Reserva = lease with { LeaseId = Guid.Empty } }, default)
                is BadRequestResult, "Token de lease invalido e rejeitado.");
            Check(await controller.Encaminhar(request with { Reserva = lease with { Tentativas = 4 } }, default)
                is BadRequestResult, "Tentativas fora do intervalo sao rejeitadas.");
            Check(await controller.Encaminhar(request, default) is ConflictResult,
                "Lease inexistente nao gera decisao financeira.");
            Check(await db.AsaasEventos.CountAsync() == 0 &&
                await db.AsaasWebhookDecisoesAuditoria.CountAsync() == 0,
                "Nenhum evento ou auditoria inventados por requisicao invalida.");
            Check(await controller.ConciliarPendencias(new(Guid.NewGuid()), default)
                is StatusCodeResult { StatusCode: 503 },
                "Conciliacao exige opt-in adicional.");
            config["Asaas:Sandbox:AdminInstallmentReconciliationEnabled"] = "true";
            Check(await controller.ConciliarPendencias(null, default) is BadRequestResult,
                "Conciliacao rejeita body ausente.");
            Check(await controller.ConciliarPendencias(new(Guid.Empty), default) is BadRequestResult,
                "Conciliacao rejeita vinculo vazio.");
            Check(await controller.ConciliarPendencias(new(Guid.NewGuid()), default) is ConflictResult,
                "Reserva inexistente nao e conciliada.");
            config["Asaas:Environment"] = "Production";
            Check(await controller.Encaminhar(request, default)
                is StatusCodeResult { StatusCode: 503 },
                "Production bloqueia encaminhamento.");
            Check(await controller.ConciliarPendencias(new(Guid.NewGuid()), default)
                is StatusCodeResult { StatusCode: 503 },
                "Production bloqueia conciliacao.");
            config["Asaas:Parcelamento:DueDateReviewSandboxEnabled"] = "true";
            Check(await controller.ConferirVencimentos(Guid.NewGuid(), default)
                is StatusCodeResult { StatusCode: 503 },
                "Production bloqueia conferencia de vencimentos.");
            Console.WriteLine($"API administrativa de parcelas: {checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
    private sealed class FakeHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct) =>
            throw new InvalidOperationException("Nenhuma chamada HTTP permitida nos testes de autorizacao.");
    }
}
