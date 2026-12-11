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

internal static class AsaasWebhookMonitoramentoTests
{
    internal static async Task RunAsync()
    {
        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }

        var dbName = "PVHSAUDE_AsaasMonitor_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + dbName +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Asaas:Enabled"] = "true",
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Sandbox:AllEventsInboxEnabled"] = "true",
            ["Asaas:Sandbox:QueueReservationEnabled"] = "true",
            ["Asaas:Sandbox:QueueRecoveryEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedInspectionEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedDecisionEnabled"] = "true",
            ["Asaas:Sandbox:AdminWebhookReviewEnabled"] = "true",
            ["Asaas:Sandbox:WebhookMonitoringEnabled"] = "false",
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
            var decisoes = new AsaasWebhookDecisaoSupervisionadaService(db, cfg, inspector);
            var monitor = new AsaasWebhookMonitoramentoService(db, cfg, inbox);
            Check(!monitor.Habilitado, "Monitoramento desligado por padrao");

            var controller = new AsaasWebhookAdminController(fila, inspector, decisoes, cfg, monitor)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext()
                }
            };
            var userId = Guid.NewGuid();
            ClaimsPrincipal Principal(string role, bool menu) =>
                new(new ClaimsIdentity(new []
                {
                    new Claim(ClaimTypes.Role, role),
                    new Claim(ClaimTypes.NameIdentifier, userId.ToString())
                }.Concat(menu ? new [] { new Claim(AcessoMenu.Claim, "Financeiro") } :
                    Array.Empty<Claim>()), "Teste"));
            controller.HttpContext.User = Principal("Comum", true);
            Check(await controller.Monitoramento(null) is ForbidResult,
                "Operador comum nao consulta indicadores");
            controller.HttpContext.User = Principal("Administrador", false);
            Check(await controller.Monitoramento(null) is ForbidResult,
                "Administrador sem Financeiro nao consulta indicadores");
            controller.HttpContext.User = Principal("Administrador", true);
            Check(await controller.Monitoramento(null) is StatusCodeResult { StatusCode: 503 },
                "API retorna 503 enquanto gate esta desligado");
            cfg["Asaas:Sandbox:WebhookMonitoringEnabled"] = "true";
            Check(monitor.Habilitado, "Opt-in ativa somente monitoramento");
            Check(await controller.Monitoramento("Outro") is BadRequestResult,
                "Filtro de estado invalido e rejeitado");
            Check(await controller.Monitoramento(null, 0) is BadRequestResult,
                "Pagina fora dos limites e rejeitada");
            var ids = Enumerable.Range(0, 3)
                .Select(_ => "evt_" + Guid.NewGuid().ToString("N")).ToArray();
            foreach (var id in ids)
            {
                using var payload = JsonDocument.Parse(JsonSerializer.Serialize(
                    new { id, @event = "PAYMENT_RECEIVED", environment = "Sandbox" }));
                Check(await inbox.ReceberAsync(payload.RootElement, default),
                    "Evento criptografado inserido na inbox");
            }
            var reservada = await fila.ReservarProximoAsync(default);
            Check(reservada is not null, "Evento reservado para o teste");
            var revisao = await monitor.ConsultarAsync(null, 1, default);
            Check(revisao.Pendentes == 2 && revisao.Reservados == 1 &&
                revisao.Concluidos == 0 && revisao.FalhasDefinitivas == 0 &&
                revisao.Eventos.Count == 3,
                "Resumo operacional reflete os quatro estados");
            Check(revisao.Eventos.All(x => x.Tipo == "PAYMENT_RECEIVED" &&
                x.Decisao == null && x.Tentativas is 0 or 1),
                "Lista apresenta apenas metadados operacionais");
            Check(!JsonSerializer.Serialize(revisao).Contains("PayloadCifrado") &&
                !JsonSerializer.Serialize(revisao).Contains("LeaseId"),
                "Painel nao revela payload cifrado nem token de lease");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE dbo.AsaasEventoFila
                  SET LeaseAteUtc = DATEADD(SECOND, -1, SYSUTCDATETIME())
                  WHERE EventoId = {reservada!.EventoId}");
            var vencida = await monitor.ConsultarAsync("Reservado", 1, default);
            Check(vencida.ReservasVencidas == 1 && vencida.Eventos.Count == 1 &&
                vencida.Eventos[0].EventoId == reservada.EventoId,
                "Reserva vencida e filtro de estado identificados");
            Check((await monitor.ConsultarAsync("Pendente", 1, default)).Eventos.Count == 2,
                "Filtro pendente mostra somente eventos pendentes");
            Check((await monitor.ConsultarAsync(null, 2, default)).Eventos.Count == 0,
                "Paginacao vazia nao gera erro");
            Check(await controller.Monitoramento(null) is OkObjectResult
                { Value: AsaasWebhookMonitoramentoVm },
                "API administrativa retorna indicadores em leitura");
            Check(await db.AsaasBaixas.CountAsync() == 0 &&
                await db.AsaasEventosRecepcao.AllAsync(x => x.ProcessadoEmUtc == null),
                "Monitoramento nao altera financeiro nem confirma evento");
            cfg["Asaas:Environment"] = "Production";
            Check(!monitor.Habilitado &&
                await controller.Monitoramento(null) is StatusCodeResult { StatusCode: 503 },
                "Produçao permanece bloqueada");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
