using System.Security.Cryptography;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;

internal static class AsaasWebhookDecisaoAuditoriaTests
{
    internal static async Task RunAsync()
    {
        static void Check(bool valid, string label)
        {
            if (!valid) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        var dbName = "PVHSAUDE_AsaasDecisao_" + Guid.NewGuid().ToString("N")[..8];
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
            ["Asaas:Sandbox:SupervisedDecisionEnabled"] = "false",
            ["Asaas:WebhookAuthToken"] = "token-fixture",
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
            var service = new AsaasWebhookDecisaoSupervisionadaService(db, cfg, inspector);
            Check(!service.Habilitado, "Decisao bloqueada por padrao");
            var eventId = "evt_" + Guid.NewGuid().ToString("N");
            using var document = JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                id = eventId, @event = "PAYMENT_RECEIVED", environment = "Sandbox"
            }));
            Check(await inbox.ReceberAsync(document.RootElement, default),
                "Evento cifrado recebido no SQL isolado");
            var reserva = await fila.ReservarProximoAsync(default);
            Check(reserva is not null, "Lease criado para auditoria");
            bool blocked = false;
            try
            {
                await service.RegistrarAsync(reserva!, "EncaminharRevisao",
                    "auditor-teste", "Revisao manual necessaria", default);
            }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked, "Gate separado impede decisao nao autorizada");
            cfg["Asaas:Sandbox:SupervisedDecisionEnabled"] = "true";
            Check(service.Habilitado, "Gate de auditoria habilitado apenas no teste");
            blocked = false;
            try
            {
                await service.RegistrarAsync(reserva!, "AprovarPagamento",
                    "auditor-teste", "Revisao manual necessaria", default);
            }
            catch (ArgumentException) { blocked = true; }
            Check(blocked, "Decisao financeira nao prevista e rejeitada");
            blocked = false;
            try
            {
                await service.RegistrarAsync(reserva!, "EncaminharRevisao",
                    "auditor-teste", "curto", default);
            }
            catch (ArgumentException) { blocked = true; }
            Check(blocked, "Justificativa insuficiente e rejeitada");
            Check(!await service.RegistrarAsync(reserva! with { LeaseId = Guid.NewGuid() },
                "EncaminharRevisao", "auditor-teste", "Justificativa detalhada", default),
                "Token de lease alheio nao registra decisao");
            Check(await db.AsaasWebhookDecisoesAuditoria.CountAsync() == 0,
                "Tentativas invalidas nao persistem registro");
            Check(await service.RegistrarAsync(reserva!, "EncaminharRevisao",
                "auditor-teste", "Encaminhar para conferencia humana", default),
                "Decisao humana registrada e lease concluido na mesma transacao");
            var saved = await service.ConsultarAsync(eventId, default);
            Check(saved is not null && saved.Decisao == "EncaminharRevisao" &&
                saved.ResponsavelId == "auditor-teste" &&
                saved.Justificativa == "Encaminhar para conferencia humana",
                "Registro contem decisao, responsavel e justificativa");
            Check(await db.AsaasEventosFila.AsNoTracking().AnyAsync(x =>
                x.EventoId == eventId && x.Estado == AsaasEventoFila.Concluido &&
                x.LeaseId == null && x.LeaseAteUtc == null),
                "Conclusao de lease e gravacao de decisao sao atomicas");
            Check(!await service.RegistrarAsync(reserva!, "Rejeitar",
                "outro-auditor", "Tentativa posterior nao autorizada", default),
                "Lease concluido nao aceita decisao conflitante");
            Check(await db.AsaasWebhookDecisoesAuditoria.CountAsync() == 1,
                "Um evento admite somente uma decisao");
            Check(await db.AsaasEventosRecepcao.AllAsync(x => x.ProcessadoEmUtc == null) &&
                await db.AsaasBaixas.CountAsync() == 0 &&
                await db.AsaasEventos.CountAsync() == 0,
                "Auditoria nao dispara baixa nem conciliacao");
            cfg["Asaas:Environment"] = "Production";
            Check(!service.Habilitado, "Ambiente Production bloqueado");
            cfg["Asaas:Environment"] = "Sandbox";
            cfg["Asaas:Sandbox:SupervisedDecisionEnabled"] = "false";
            Check(!service.Habilitado, "Desligamento do gate preserva auditoria");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
