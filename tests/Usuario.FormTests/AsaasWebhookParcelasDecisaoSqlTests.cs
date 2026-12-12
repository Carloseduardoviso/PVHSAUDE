using System.Security.Cryptography;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasWebhookParcelasDecisaoSqlTests
{
    private static int count;
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        count++;
        Console.WriteLine("PASS: " + description);
    }
    private static async Task Reject(Func<Task> op, string description)
    {
        try { await op(); }
        catch (InvalidOperationException) { Check(true, description); return; }
        throw new Exception("FAIL: " + description);
    }
    public static async Task Run()
    {
        var database = "PVHSAUDE_AsaasDecision_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Sandbox:AllEventsInboxEnabled"] = "true",
            ["Asaas:Sandbox:QueueReservationEnabled"] = "true",
            ["Asaas:Sandbox:QueueRecoveryEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedInspectionEnabled"] = "true",
            ["Asaas:Sandbox:SupervisedDecisionEnabled"] = "true",
            ["Asaas:Sandbox:InstallmentBridgeEnabled"] = "true",
            ["Asaas:Sandbox:InstallmentBridgeDecisionEnabled"] = "false",
            ["Asaas:WebhookAuthToken"] = "token-somente-teste",
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"] =
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var plano = new Plano("Plano teste decisoes", null, 100m, Periodicidade.Mensal, null);
            var adesao = new IntencaoVenda("Teste decisoes", "decisoes@example.invalid",
                "69999999999", "52998224725", plano.Id, plano.Nome, plano.Valor,
                0, "Endereco teste", "");
            db.AddRange(plano, adesao);
            await db.SaveChangesAsync();
            var reserva = new AsaasCobrancaVinculo(adesao.Id, null, adesao.Id, 100m,
                DateTime.UtcNow.Date.AddDays(7), "CREDIT_CARD");
            reserva.ConfigurarParcelamento(3, 100m, 100m, "teste");
            reserva.MarcarResultadoIncerto();
            reserva.VincularCobranca("pay_dec_1");
            reserva.VincularParcelamentoAsaas("ins_dec");
            db.AsaasCobrancas.Add(reserva);
            await db.SaveChangesAsync();
            await new AsaasParcelasControleService(db).RegistrarGrupoConferidoAsync(
                reserva.Id, new[] {
                    new AsaasParcelaVerificada("pay_dec_1", 1, 33.33m),
                    new AsaasParcelaVerificada("pay_dec_2", 2, 33.33m),
                    new AsaasParcelaVerificada("pay_dec_3", 3, 33.34m)
                }, default);
            var inbox = new AsaasWebhookRecepcaoGenerica(db, config);
            var queue = new AsaasWebhookFilaStore(db, config, inbox);
            var inspector = new AsaasWebhookInspecaoSupervisionada(db, config, inbox);
            var bridge = new AsaasWebhookParcelasPonteSupervisionada(db, config, inspector);
            var decision = new AsaasWebhookParcelasDecisaoSupervisionada(db, config, bridge);
            async Task<AsaasEventoFilaReserva> Criar(string id, string tipo, string pagamento)
            {
                using var payload = JsonDocument.Parse(JsonSerializer.Serialize(new {
                    id, @event = tipo, environment = "Sandbox",
                    payment = new { id = pagamento, environment = "Sandbox" }
                }));
                Check(await inbox.ReceberAsync(payload.RootElement, default),
                    "Envelope recebido pela inbox cifrada.");
                return (await queue.ReservarProximoAsync(default))!;
            }
            var id = "evt_" + Guid.NewGuid().ToString("N");
            var lease = await Criar(id, "PAYMENT_RECEIVED", "pay_dec_1");
            Check(!decision.Habilitado, "Fechamento da ponte desabilitado por padrao.");
            await Reject(() => decision.EncaminharEConcluirAsync(lease,
                "auditor-local", "Evento recebido e revisado manualmente", default),
                "Gate bloqueia processamento antes de qualquer escrita.");
            config["Asaas:Sandbox:InstallmentBridgeDecisionEnabled"] = "true";
            Check(decision.Habilitado, "Gate independente habilita somente o teste.");
            Check(!await decision.EncaminharEConcluirAsync(
                lease with { LeaseId = Guid.NewGuid() }, "auditor-local",
                "Evento de teste revisado manualmente", default),
                "Lease de terceiro nao gera auditoria nem encerramento.");
            Check(await db.AsaasWebhookDecisoesAuditoria.CountAsync() == 0 &&
                await db.AsaasEventos.CountAsync() == 0,
                "Lease falso nao insere registro financeiro.");
            Check(await decision.EncaminharEConcluirAsync(lease,
                "auditor-local", "Evento revisado e encaminhado para conciliacao", default),
                "Ponte registra inbox e conclui lease auditado.");
            Check(await db.AsaasEventosFila.AnyAsync(x =>
                x.EventoId == id && x.Estado == AsaasEventoFila.Concluido &&
                x.LeaseId == null && x.LeaseAteUtc == null),
                "Lease vigente foi fechado de forma condicional.");
            Check(await db.AsaasWebhookDecisoesAuditoria.CountAsync() == 1 &&
                await db.AsaasWebhookDecisoesAuditoria.AnyAsync(x =>
                    x.EventoId == id && x.Decisao == "EncaminharRevisao" &&
                    x.ResponsavelId == "auditor-local"),
                "Auditoria da revisao gravada com identidade e motivo.");
            Check(await db.AsaasEventosRecepcao.AnyAsync(x =>
                x.EventoId == id && x.ProcessadoEmUtc != null) &&
                await db.AsaasEventos.AnyAsync(x =>
                    x.EventoId == id && x.ProcessadoEmUtc == null),
                "Inbox generica concluida sem confirmar pagamento financeiro.");
            Check(!await decision.EncaminharEConcluirAsync(lease,
                "auditor-local", "Evento revisado e encaminhado para conciliacao", default),
                "Reentrada nao conclui nem audita um segundo lease.");
            Check(await db.AsaasWebhookDecisoesAuditoria.CountAsync() == 1 &&
                await db.AsaasEventos.CountAsync() == 1,
                "Nenhuma auditoria ou evento financeiro duplicado.");
            Check(await db.AsaasBaixas.CountAsync() == 0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Sem baixa de adesao, criacao de contrato ou carteirinha.");
            var desconhecido = "evt_" + Guid.NewGuid().ToString("N");
            var outroLease = await Criar(desconhecido, "PAYMENT_REFUNDED", "pay_fora");
            Check(!await decision.EncaminharEConcluirAsync(outroLease, "auditor-local",
                "Evento para parcela sem vinculo no ledger", default),
                "Parcela desconhecida nao conclui lease.");
            Check(await db.AsaasEventosFila.AnyAsync(x =>
                x.EventoId == desconhecido && x.Estado == AsaasEventoFila.Reservado),
                "Lease desconhecido permanece em revisao.");
            config["Asaas:Environment"] = "Production";
            Check(!decision.Habilitado, "Production desliga a decisao da ponte.");
            Console.WriteLine($"Decisao supervisionada de parcelas: {count} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
