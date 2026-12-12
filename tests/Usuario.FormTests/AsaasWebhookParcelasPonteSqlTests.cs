using System.Security.Cryptography;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasWebhookParcelasPonteSqlTests
{
    private static int checks;
    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new Exception("FAIL: " + detail);
        Console.WriteLine("PASS: " + detail);
        checks++;
    }
    private static async Task Reject(Func<Task> action, string detail)
    {
        try { await action(); }
        catch (InvalidOperationException) { Check(true, detail); return; }
        throw new Exception("FAIL: " + detail);
    }

    public static async Task Run()
    {
        var database = "PVHSAUDE_ParcPonte_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Enabled"] = "true",
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Sandbox:AllEventsInboxEnabled"] = "true",
            ["Asaas:Sandbox:QueueReservationEnabled"] = "true",
            ["Asaas:Sandbox:QueueRecoveryEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedInspectionEnabled"] = "true",
            ["Asaas:Sandbox:InstallmentBridgeEnabled"] = "false",
            ["Asaas:WebhookAuthToken"] = "sandbox-test-token",
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"] =
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var plano = new Plano("Plano evento", null, 100m, Periodicidade.Mensal, null);
            var adesao = new IntencaoVenda("Teste ponte", "ponte@example.invalid",
                "69999999999", "52998224725", plano.Id, plano.Nome, plano.Valor,
                0, "Endereco teste", "");
            db.AddRange(plano, adesao);
            await db.SaveChangesAsync();
            var reserva = new AsaasCobrancaVinculo(adesao.Id, null, adesao.Id, 100m,
                DateTime.UtcNow.AddDays(7), "CREDIT_CARD");
            reserva.ConfigurarParcelamento(3, 100m, 100m, "v1-ponte");
            reserva.MarcarResultadoIncerto();
            reserva.VincularCobranca("pay_ponte_1");
            reserva.VincularParcelamentoAsaas("ins_ponte");
            db.AsaasCobrancas.Add(reserva);
            await db.SaveChangesAsync();
            await new AsaasParcelasControleService(db).RegistrarGrupoConferidoAsync(
                reserva.Id, new[] { new AsaasParcelaVerificada("pay_ponte_1", 1, 33.33m),
                new AsaasParcelaVerificada("pay_ponte_2", 2, 33.33m),
                new AsaasParcelaVerificada("pay_ponte_3", 3, 33.34m) }, default);
            var inbox = new AsaasWebhookRecepcaoGenerica(db, cfg);
            var fila = new AsaasWebhookFilaStore(db, cfg, inbox);
            var inspecao = new AsaasWebhookInspecaoSupervisionada(db, cfg, inbox);
            var bridge = new AsaasWebhookParcelasPonteSupervisionada(db, cfg, inspecao);

            async Task<AsaasEventoFilaReserva> Evento(string id, string tipo, string pagamento)
            {
                using var doc = JsonDocument.Parse(JsonSerializer.Serialize(new {
                    id, @event = tipo, environment = "Sandbox",
                    payment = new { id = pagamento, environment = "Sandbox" }
                }));
                Check(await inbox.ReceberAsync(doc.RootElement, default),
                    "Novo envelope cifrado armazenado na inbox e fila.");
                return (await fila.ReservarProximoAsync(default))!;
            }

            var id1 = "evt_" + Guid.NewGuid().ToString("N");
            var primeiro = await Evento(id1, "PAYMENT_RECEIVED", "pay_ponte_1");
            Check(!bridge.Habilitado, "Ponte desabilitada por padrao.");
            await Reject(() => bridge.EncaminharAsync(primeiro, default),
                "Ponte sem opt-in bloqueia antes do SQL financeiro.");
            cfg["Asaas:Sandbox:InstallmentBridgeEnabled"] = "true";
            Check(bridge.Habilitado, "Ponte exige opt-in independente.");
            var invalida = await bridge.EncaminharAsync(
                primeiro with { LeaseId = Guid.NewGuid() }, default);
            Check(!invalida.NovoEvento, "Lease falsificado nao encaminha evento.");
            var feito = await bridge.EncaminharAsync(primeiro, default);
            Check(feito is { Estado: "Encaminhado", NovoEvento: true } &&
                await db.AsaasEventos.CountAsync() == 1,
                "Envelope integro de parcela conhecida cria inbox financeira.");
            var repetido = await bridge.EncaminharAsync(primeiro, default);
            Check(repetido is { Estado: "JaEncaminhado", NovoEvento: false } &&
                await db.AsaasEventos.CountAsync() == 1,
                "Reexecucao nao duplica evento financeiro.");
            Check(await db.AsaasEventosFila.AnyAsync(x =>
                x.EventoId == id1 && x.Estado == AsaasEventoFila.Reservado),
                "Ponte nao conclui lease existente.");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasEventoWebhook SET CobrancaAsaasId={"pay_conflitante"} WHERE EventoId={id1}");
            var conflito = await bridge.EncaminharAsync(primeiro, default);
            Check(conflito is { Estado: "ConflitoEvento", NovoEvento: false },
                "ID de evento ja existente com pagamento diferente e rejeitado.");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasEventoWebhook SET CobrancaAsaasId={"pay_ponte_1"} WHERE EventoId={id1}");
            Check(await db.AsaasEventosRecepcao.AllAsync(x => x.ProcessadoEmUtc == null) &&
                await db.AsaasEventos.AllAsync(x => x.ProcessadoEmUtc == null) &&
                await db.AsaasBaixas.CountAsync() == 0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Ponte nao confirma pagamento nem libera carteirinha.");

            var id2 = "evt_" + Guid.NewGuid().ToString("N");
            var desconhecido = await Evento(id2, "PAYMENT_RECEIVED", "pay_fora");
            Check((await bridge.EncaminharAsync(desconhecido, default)).Estado == "ParcelaDesconhecida" &&
                await db.AsaasEventos.CountAsync() == 1,
                "Pagamento fora do ledger bloqueado.");
            var id3 = "evt_" + Guid.NewGuid().ToString("N");
            var naoFinanceiro = await Evento(id3, "SUBSCRIPTION_CREATED", "pay_ponte_2");
            Check(!(await bridge.EncaminharAsync(naoFinanceiro, default)).NovoEvento,
                "Evento nao financeiro nunca vira recebimento.");
            var id4 = "evt_" + Guid.NewGuid().ToString("N");
            var adulterado = await Evento(id4, "PAYMENT_REFUNDED", "pay_ponte_2");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasEventoRecepcao SET PayloadHash={new string('0', 64)} WHERE EventoId={id4}");
            Check(!(await bridge.EncaminharAsync(adulterado, default)).NovoEvento,
                "Envelope adulterado nao entra na inbox financeira.");
            cfg["Asaas:Environment"] = "Production";
            Check(!bridge.Habilitado, "Ambiente Production desliga a ponte.");
            Console.WriteLine($"Ponte fila de parcelas: {checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
