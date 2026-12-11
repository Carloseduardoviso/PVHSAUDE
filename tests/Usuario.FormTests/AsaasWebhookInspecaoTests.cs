using System.Security.Cryptography;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;

internal static class AsaasWebhookInspecaoTests
{
    internal static async Task RunAsync()
    {
        static void Check(bool value, string label)
        {
            if (!value) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        var database = "PVHSAUDE_AsaasInspecao_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Enabled"] = "true",
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Sandbox:AllEventsInboxEnabled"] = "true",
            ["Asaas:Sandbox:QueueReservationEnabled"] = "true",
            ["Asaas:Sandbox:QueueRecoveryEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedInspectionEnabled"] = "false",
            ["Asaas:WebhookAuthToken"] = "token-fixture",
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"] =
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var inbox = new AsaasWebhookRecepcaoGenerica(db, config);
            var fila = new AsaasWebhookFilaStore(db, config, inbox);
            var inspeccao = new AsaasWebhookInspecaoSupervisionada(db, config, inbox);
            Check(!inspeccao.Habilitado, "Inspecao desligada por padrao");
            var id = "evt_" + Guid.NewGuid().ToString("N");
            using var document = JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                id, @event = "PAYMENT_RECEIVED", environment = "Sandbox",
                payment = new { environment = "Sandbox", customer = "dado-restrito" }
            }));
            Check(await inbox.ReceberAsync(document.RootElement, default),
                "Recepcao preserva envelope cifrado");
            var reserva = await fila.ReservarProximoAsync(default);
            Check(reserva is not null, "Reserva criada para inspecao");
            bool blocked = false;
            try { await inspeccao.InspecionarAsync(reserva!, default); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked, "Inspecao nao inicia sem opt-in");
            config["Asaas:Sandbox:SupervisedInspectionEnabled"] = "true";
            Check(inspeccao.Habilitado, "Inspecao exige opt-in explicito");
            var invalida = await inspeccao.InspecionarAsync(
                reserva! with { LeaseId = Guid.NewGuid() }, default);
            Check(invalida.Status == "ReservaInvalida" && !invalida.IntegridadeValida,
                "Lease falso nao permite acesso ao envelope");
            var resultado = await inspeccao.InspecionarAsync(reserva!, default);
            Check(resultado.Status == "IntegridadeValidada" && resultado.IntegridadeValida &&
                resultado.Classificacao == "RevisaoFinanceira" && resultado.Tentativas == 1,
                "Pagamento integro exige revisao financeira");
            Check(!JsonSerializer.Serialize(resultado).Contains("dado-restrito"),
                "Retorno nao expõe dados do pagador");
            Check(await db.AsaasEventosRecepcao.AllAsync(x => x.ProcessadoEmUtc == null) &&
                await db.AsaasBaixas.CountAsync() == 0,
                "Inspecao nao processa pagamento nem gera baixa");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE dbo.AsaasEventoRecepcao SET PayloadHash = {new string('0', 64)}
                   WHERE EventoId = {id}");
            var divergente = await inspeccao.InspecionarAsync(reserva!, default);
            Check(divergente.Status == "IntegridadeDivergente" && !divergente.IntegridadeValida,
                "Hash adulterado e rejeitado");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE dbo.AsaasEventoRecepcao SET PayloadCifrado = {"invalid-base64"}
                   WHERE EventoId = {id}");
            var corrompido = await inspeccao.InspecionarAsync(reserva!, default);
            Check(corrompido.Status == "EnvelopeInvalido" && !corrompido.IntegridadeValida,
                "Envelope corrompido e rejeitado");
            config["Asaas:Environment"] = "Production";
            Check(!inspeccao.Habilitado, "Production bloqueia inspecao");
            config["Asaas:Environment"] = "Sandbox";
            config["Asaas:Sandbox:SupervisedInspectionEnabled"] = "false";
            Check(!inspeccao.Habilitado, "Desligamento imediato preserva fila");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
