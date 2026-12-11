using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;

internal static class AsaasWebhookAdminTests
{
    internal static async Task RunAsync()
    {
        static void Check(bool passed, string label)
        {
            if (!passed) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        var dbName = "PVHSAUDE_AsaasAdminWebhook_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + dbName +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Sandbox:AllEventsInboxEnabled"] = "true",
            ["Asaas:Sandbox:QueueReservationEnabled"] = "true",
            ["Asaas:Sandbox:QueueRecoveryEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedInspectionEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedDecisionEnabled"] = "true",
            ["Asaas:Sandbox:AdminWebhookReviewEnabled"] = "false",
            ["Asaas:WebhookAuthToken"] = "fixture-token",
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"] =
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var inbox = new AsaasWebhookRecepcaoGenerica(db, cfg);
            var fila = new AsaasWebhookFilaStore(db, cfg, inbox);
            var inspector = new AsaasWebhookInspecaoSupervisionada(db, cfg, inbox);
            var decisao = new AsaasWebhookDecisaoSupervisionadaService(db, cfg, inspector);
            var admin = new AsaasWebhookAdminController(fila, inspector, decisao, cfg);
            var http = new DefaultHttpContext();
            admin.ControllerContext = new ControllerContext { HttpContext = http };
            var userId = Guid.NewGuid();
            ClaimsPrincipal Principal(string role, bool menu, bool identity) =>
                new(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Role, role),
                    new Claim(ClaimTypes.NameIdentifier, identity ? userId.ToString() : "invalido")
                }.Concat(menu ? new[] { new Claim(AcessoMenu.Claim, "Financeiro") } :
                    Array.Empty<Claim>()), "Teste"));
            http.User = Principal("Comum", true, true);
            Check(await admin.Reservar(default) is ForbidResult,
                "Operador comum nao reserva webhook");
            Check(await admin.Auditoria("evento", default) is ForbidResult,
                "Operador comum nao consulta auditoria");
            http.User = Principal("Administrador", false, true);
            Check(await admin.Reservar(default) is ForbidResult,
                "Administrador sem menu Financeiro e bloqueado");
            http.User = Principal("Administrador", true, false);
            Check(await admin.Reservar(default) is UnauthorizedResult,
                "Identidade sem GUID valido e rejeitada");
            http.User = Principal("Administrador", true, true);
            Check(await admin.Reservar(default) is StatusCodeResult { StatusCode: 503 },
                "Rotas administrativas inativas por padrao");
            cfg["Asaas:Sandbox:AdminWebhookReviewEnabled"] = "true";
            var eventId = "evt_" + Guid.NewGuid().ToString("N");
            using var payload = JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                id = eventId, @event = "PAYMENT_RECEIVED", environment = "Sandbox"
            }));
            Check(await inbox.ReceberAsync(payload.RootElement, default),
                "Webhook de teste recebido com criptografia");
            Check(await admin.Reservar(default) is OkObjectResult,
                "Administrador habilitado reserva evento");
            // Controlador retorna apenas o contrato de reserva para cliente autorizado.
            var reserva = await db.AsaasEventosFila.AsNoTracking().SingleAsync();
            var model = new AsaasWebhookReservaAdminVm(eventId, reserva.LeaseId!.Value,
                reserva.LeaseAteUtc!.Value, reserva.Tentativas);
            Check(await admin.Inspecionar(model with { LeaseId = Guid.NewGuid() }, default)
                    is ConflictResult,
                "Inspecao rejeita token de lease adulterado");
            var result = await admin.Inspecionar(model, default);
            Check(result is OkObjectResult { Value: AsaasWebhookInspecaoResultado
                { IntegridadeValida: true, Classificacao: "RevisaoFinanceira" } },
                "Inspecao administrativa responde sem dados pessoais");
            Check(await admin.Decidir(new(model, "AprovarPagamento",
                    "Decisao inexistente nao e permitida"), default) is BadRequestResult,
                "API nao aceita aprovacao direta de pagamento");
            Check(await admin.Decidir(new(model, "EncaminharRevisao", "curto"), default)
                    is BadRequestResult,
                "API exige justificativa suficiente");
            http.User = Principal("Comum", true, true);
            Check(await admin.Decidir(new(model, "EncaminharRevisao",
                    "Solicitada verificacao humana"), default) is ForbidResult,
                "Operador comum nao pode registrar decisao");
            http.User = Principal("Administrador", true, true);
            Check(await admin.Decidir(new(model, "EncaminharRevisao",
                    "Encaminhar para revisao manual"), default) is NoContentResult,
                "Administrador registra decisao supervisionada");
            var audit = await db.AsaasWebhookDecisoesAuditoria.AsNoTracking().SingleAsync();
            Check(audit.ResponsavelId == userId.ToString("N"),
                "Identidade de auditoria derivada de claim autenticado");
            Check(await admin.Auditoria(eventId, default) is OkObjectResult
                { Value: AsaasWebhookAuditoriaAdminVm },
                "Auditoria pode ser consultada com acesso financeiro");
            Check(await admin.Decidir(new(model, "Rejeitar",
                    "Tentativa de decisao conflitante"), default) is ConflictResult,
                "Decisao repetida ou conflitante e rejeitada");
            Check(await db.AsaasWebhookDecisoesAuditoria.CountAsync() == 1 &&
                  await db.AsaasBaixas.CountAsync() == 0 &&
                  await db.AsaasEventosRecepcao.AllAsync(e => e.ProcessadoEmUtc == null),
                "Rotas nao efetuam baixa ou conciliacao financeira");
            cfg["Asaas:Environment"] = "Production";
            Check(await admin.Auditoria(eventId, default) is StatusCodeResult { StatusCode: 503 },
                "Rotas inacessiveis em Production");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
