using System.Security.Cryptography;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;

internal static class AsaasWebhookFilaTests
{
    internal static async Task RunAsync()
    {
        static void Check(bool ok, string description)
        {
            if (!ok) throw new Exception("FAIL: " + description);
            Console.WriteLine("PASS: " + description);
        }

        var database = "PVHSAUDE_AsaasFilaTeste_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Enabled"] = "true",
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Sandbox:AllEventsInboxEnabled"] = "true",
            ["Asaas:Sandbox:QueueReservationEnabled"] = "false",
            ["Asaas:WebhookAuthToken"] = "fila-" + Guid.NewGuid().ToString("N"),
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"] =
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var inbox = new AsaasWebhookRecepcaoGenerica(db, cfg);
            var fila = new AsaasWebhookFilaStore(db, cfg, inbox);
            Check(!fila.Habilitado, "Reserva bloqueada por padrao");
            bool blocked = false;
            try { await fila.ReservarProximoAsync(default); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked, "Sem opt-in nao inicia reserva SQL");
            var events = Enumerable.Range(0, 3)
                .Select(i => "evt_" + Guid.NewGuid().ToString("N")).ToArray();
            foreach (var eventId in events)
            {
                using var payload = JsonDocument.Parse(JsonSerializer.Serialize(new {
                    id = eventId, @event = "SUBSCRIPTION_CREATED", environment = "Sandbox" }));
                Check(await inbox.ReceberAsync(payload.RootElement, default),
                    "Webhook gravado junto com entrada de fila");
                Check(!await inbox.ReceberAsync(payload.RootElement, default),
                    "Reentrega nao re-enfileira evento");
            }
            Check(await db.AsaasEventosRecepcao.CountAsync() == 3 &&
                await db.AsaasEventosFila.CountAsync() == 3,
                "Inbox e fila atomicas, uma entrada por identificador");
            Check(await db.AsaasEventosFila.AllAsync(x =>
                x.Estado == AsaasEventoFila.Pendente && x.Tentativas == 0 &&
                x.LeaseId == null && x.LeaseAteUtc == null),
                "Estado inicial sempre pendente e nao reservado");

            cfg["Asaas:Sandbox:QueueReservationEnabled"] = "true";
            Check(fila.Habilitado, "Reserva so autorizada por flag isolada");
            var reservations = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
            {
                await using var independent = new Context(options, null!);
                var service = new AsaasWebhookFilaStore(independent, cfg,
                    new AsaasWebhookRecepcaoGenerica(independent, cfg));
                return await service.ReservarProximoAsync(default);
            }));
            Check(reservations.Count(r => r is not null) == 3 &&
                reservations.Where(r => r is not null).Select(r => r!.EventoId).Distinct().Count() == 3,
                "Seis consumidores concorrentes reservam tres eventos distintos");
            Check(reservations.Where(r => r is not null).All(r =>
                r!.LeaseId != Guid.Empty && r.Tentativas == 1 &&
                r.LeaseAteUtc > DateTime.UtcNow),
                "Reserva cria token, prazo e tentativa numero um");
            Check(await db.AsaasEventosFila.CountAsync(x =>
                x.Estado == AsaasEventoFila.Reservado && x.LeaseId != null &&
                x.LeaseAteUtc != null && x.Tentativas == 1) == 3,
                "Estados de reserva confirmados no SQL");
            Check(await fila.ReservarProximoAsync(default) is null,
                "Evento ja reservado nao retorna para outra instancia");
            Check(await db.AsaasEventosRecepcao.AllAsync(x => x.ProcessadoEmUtc == null) &&
                await db.AsaasEventos.CountAsync() == 0 &&
                await db.AsaasBaixas.CountAsync() == 0,
                "Sem baixa financeira, sem conciliacao e sem processamento");
            // A conclusao/falha/recuperacao sao bloqueadas sem opt-in adicional.
            var first = reservations.First(r => r is not null)!;
            blocked = false;
            try { await fila.ConcluirReservaAsync(first.EventoId, first.LeaseId, default); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked, "Conclusao bloqueada sem opt-in de recuperacao");
            cfg["Asaas:Sandbox:QueueRecoveryEnabled"] = "true";
            Check(!await fila.ConcluirReservaAsync(first.EventoId, Guid.NewGuid(), default),
                "Token de outro consumidor nao conclui lease");
            Check(await fila.ConcluirReservaAsync(first.EventoId, first.LeaseId, default),
                "Conclusao valida o token do lease atual");
            Check(!await fila.ConcluirReservaAsync(first.EventoId, first.LeaseId, default),
                "Conclusao repetida e idempotente sem novo efeito");
            Check(await db.AsaasEventosFila.AsNoTracking().AnyAsync(x =>
                x.EventoId == first.EventoId && x.Estado == AsaasEventoFila.Concluido &&
                x.LeaseId == null && x.LeaseAteUtc == null),
                "Concluido nao mantem token nem prazo");
            var second = reservations.Where(r => r is not null)
                .Select(r => r!).First(r => r.EventoId != first.EventoId);
            Check(!await fila.RegistrarFalhaAsync(second.EventoId, Guid.NewGuid(), default),
                "Falha nao pode ser registrada com token alheio");
            Check(await fila.RegistrarFalhaAsync(second.EventoId, second.LeaseId, default),
                "Falha explicita devolve tentativa pendente");
            var retry = await fila.ReservarProximoAsync(default);
            Check(retry is not null && retry.EventoId == second.EventoId &&
                retry.Tentativas == 2 && retry.LeaseId != second.LeaseId,
                "Repeticao reserva novo token e incrementa tentativas");
            Check(await fila.RegistrarFalhaAsync(retry!.EventoId, retry.LeaseId, default),
                "Segunda falha permite ultima tentativa");
            var last = await fila.ReservarProximoAsync(default);
            Check(last is not null && last.EventoId == second.EventoId &&
                last.Tentativas == 3, "Limite de tres tentativas respeitado");
            Check(await fila.RegistrarFalhaAsync(last!.EventoId, last.LeaseId, default),
                "Terceira falha vai para dead-letter");
            Check(await db.AsaasEventosFila.AsNoTracking().AnyAsync(x =>
                x.EventoId == second.EventoId && x.Estado == AsaasEventoFila.FalhaDefinitiva),
                "Dead-letter persiste sem nova reserva");
            var third = reservations.Where(r => r is not null)
                .Select(r => r!).Single(r => r.EventoId != first.EventoId &&
                    r.EventoId != second.EventoId);
            // Simula vencimento sem aguardar relogio, somente no LocalDB efemero.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE dbo.AsaasEventoFila SET LeaseAteUtc = DATEADD(SECOND, -1, SYSUTCDATETIME())
                   WHERE EventoId = {third.EventoId}");
            Check(!await fila.ConcluirReservaAsync(third.EventoId, third.LeaseId, default),
                "Lease vencido nao pode ser concluido tardiamente");
            var recover = await fila.RecuperarExpiradoAsync(default);
            Check(recover is not null && recover.EventoId == third.EventoId &&
                recover.Estado == AsaasEventoFila.Pendente,
                "Lease expirado retorna ao estado pendente");
            Check(!await fila.RegistrarFalhaAsync(third.EventoId, third.LeaseId, default),
                "Token antigo e rejeitado apos recuperacao");
            var recoveredReservation = await fila.ReservarProximoAsync(default);
            Check(recoveredReservation is not null &&
                recoveredReservation.EventoId == third.EventoId &&
                recoveredReservation.Tentativas == 2,
                "Evento recuperado so volta apos nova reserva");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE dbo.AsaasEventoFila SET LeaseAteUtc = DATEADD(SECOND, -1, SYSUTCDATETIME())
                   WHERE EventoId = {third.EventoId}");
            var parallelRecovery = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
            {
                await using var independent = new Context(options, null!);
                return await new AsaasWebhookFilaStore(independent, cfg,
                    new AsaasWebhookRecepcaoGenerica(independent, cfg))
                    .RecuperarExpiradoAsync(default);
            }));
            Check(parallelRecovery.Count(x => x is not null) == 1,
                "Recuperacao concorrente so devolve um lease");
            var finalReservation = await fila.ReservarProximoAsync(default);
            Check(finalReservation is not null && finalReservation.Tentativas == 3,
                "Recuperacao concorrente preserva contador de tentativas");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE dbo.AsaasEventoFila SET LeaseAteUtc = DATEADD(SECOND, -1, SYSUTCDATETIME())
                   WHERE EventoId = {third.EventoId}");
            var dead = await fila.RecuperarExpiradoAsync(default);
            Check(dead is not null && dead.Estado == AsaasEventoFila.FalhaDefinitiva,
                "Lease vencido apos ultima tentativa vira dead-letter");
            Check(await fila.ReservarProximoAsync(default) is null &&
                await fila.RecuperarExpiradoAsync(default) is null,
                "Estados terminais nao reaparecem na fila");
            Check(await db.AsaasEventosRecepcao.AllAsync(x => x.ProcessadoEmUtc == null) &&
                await db.AsaasEventos.CountAsync() == 0 &&
                await db.AsaasBaixas.CountAsync() == 0,
                "Recuperacao nao realiza conciliacao nem baixa financeira");
            cfg["Asaas:Environment"] = "Production";
            Check(!fila.Habilitado, "Production nao autoriza reserva");
            cfg["Asaas:Environment"] = "Sandbox";
            cfg["Asaas:Sandbox:QueueReservationEnabled"] = "false";
            Check(!fila.Habilitado, "Reserva pode ser desabilitada sem apagar a fila");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
