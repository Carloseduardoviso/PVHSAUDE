using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelasControleSqlTests
{
    private static int _ok;
    private static void Check(bool condition, string text)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + text);
        Console.WriteLine("PASS: " + text);
        _ok++;
    }

    private static async Task Reject(Func<Task> action, string text)
    {
        try { await action(); }
        catch (InvalidOperationException)
        {
            Check(true, text);
            return;
        }
        throw new InvalidOperationException("FAIL: " + text);
    }

    public static async Task Run()
    {
        var database = "PVHSAUDE_ParcelaLedger_" + Guid.NewGuid().ToString("N")[..10];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(db.Database.GetDbConnection().Database == database,
                "Migration ledger executada somente em SQL de testes isolado.");
            var plano = new Plano("Plano ledger", null, 100m, Periodicidade.Mensal, null);
            var adesao = new IntencaoVenda("Teste Ledger", "ledger@example.invalid",
                "69999999999", "52998224725", plano.Id, plano.Nome, plano.Valor,
                0, "Endereco de teste", "");
            db.AddRange(plano, adesao);
            await db.SaveChangesAsync();
            var vinculo = new AsaasCobrancaVinculo(adesao.Id, null, adesao.Id, 100m,
                DateTime.UtcNow.AddDays(7), "CREDIT_CARD");
            vinculo.ConfigurarParcelamento(3, 100m, 100m, "v1-teste");
            vinculo.MarcarResultadoIncerto();
            vinculo.VincularCobranca("pay_ledger_1");
            vinculo.VincularParcelamentoAsaas("ins_ledger");
            db.AsaasCobrancas.Add(vinculo);
            await db.SaveChangesAsync();
            var service = new AsaasParcelasControleService(db);
            Check(await db.AsaasEventos.CountAsync() == 0,
                "Nao existem eventos financeiros autenticados por padrao.");
            await Reject(() => service.AplicarEventoConferidoAsync("pay_ledger_1",
                "evento_inexistente", "PAYMENT_RECEIVED", default),
                "Evento sem conciliacao e rejeitado antes de alterar o ledger.");
            async Task EventoAutorizado(string id, string tipo, string pagamento)
            {
                var evento = new AsaasEventoWebhook(id, tipo, pagamento);
                evento.ConfirmarProcessamento();
                db.AsaasEventos.Add(evento);
                await db.SaveChangesAsync();
            }
            var parcelas = new List<AsaasParcelaVerificada> {
                new("pay_ledger_1", 1, 33.33m), new("pay_ledger_2", 2, 33.33m),
                new("pay_ledger_3", 3, 33.34m)
            };
            Check(await service.RegistrarGrupoConferidoAsync(vinculo.Id, parcelas, default) == 3,
                "Tres parcelas individuais persistidas com total exato.");
            Check(await service.RegistrarGrupoConferidoAsync(vinculo.Id, parcelas, default) == 3 &&
                await db.AsaasParcelas.CountAsync() == 3,
                "Repeticao idempotente nao cria parcelas extras.");
            await Reject(() => service.RegistrarGrupoConferidoAsync(
                vinculo.Id, new[] {
                    new AsaasParcelaVerificada("pay_ledger_1", 1, 33.33m),
                    new AsaasParcelaVerificada("pay_ledger_2", 2, 33.33m),
                    new AsaasParcelaVerificada("pay_errado", 3, 33.34m)
                }, default), "Divergencia com registros anteriores bloqueada.");
            var antes = await service.ResumirAsync(vinculo.Id, default);
            Check(antes.TotalParcelas == 3 && antes.ParcelasRecebidas == 0 &&
                !antes.TodasRecebidas, "Parcela ainda pendente nao da baixa.");
            await EventoAutorizado("evt_confirm_1", "PAYMENT_RECEIVED", "pay_ledger_1");
            Check(await service.AplicarEventoConferidoAsync("pay_ledger_1",
                "evt_confirm_1", "PAYMENT_RECEIVED", default),
                "Confirma uma parcela isoladamente.");
            Check(!await service.AplicarEventoConferidoAsync("pay_ledger_1",
                "evt_confirm_1", "PAYMENT_RECEIVED", default),
                "Evento duplicado da mesma parcela nao altera novamente.");
            var parcial = await service.ResumirAsync(vinculo.Id, default);
            Check(parcial.ValorRecebido == 33.33m && parcial.ParcelasRecebidas == 1 &&
                !parcial.TodasRecebidas,
                "Recebimento parcial nao e quitacao integral.");
            await EventoAutorizado("evt_confirm_outro", "PAYMENT_CONFIRMED", "pay_ledger_1");
            await Reject(() => service.AplicarEventoConferidoAsync("pay_ledger_1",
                "evt_confirm_outro", "PAYMENT_CONFIRMED", default),
                "Segundo comprovante diferente nao substitui evento original.");
            await EventoAutorizado("evt_desconhecido", "PAYMENT_CREATED", "pay_ledger_2");
            Check(!await service.AplicarEventoConferidoAsync("pay_ledger_2",
                "evt_desconhecido", "PAYMENT_CREATED", default),
                "Eventos nao financeiros nao alteram parcela.");
            await EventoAutorizado("evt_estorno_1", "PAYMENT_REFUNDED", "pay_ledger_1");
            Check(await service.AplicarEventoConferidoAsync("pay_ledger_1",
                "evt_estorno_1", "PAYMENT_REFUNDED", default),
                "Estorno invalida recebimento mas preserva historico.");
            var estornada = await service.ResumirAsync(vinculo.Id, default);
            Check(estornada.ParcelasEstornadas == 1 &&
                estornada.ValorRecebido == 0m && !estornada.TodasRecebidas,
                "Estorno reduz saldo recebido no ledger.");
            await EventoAutorizado("evt_confirm_apos_estorno", "PAYMENT_RECEIVED", "pay_ledger_1");
            await Reject(() => service.AplicarEventoConferidoAsync("pay_ledger_1",
                "evt_confirm_apos_estorno", "PAYMENT_RECEIVED", default),
                "Parcela estornada nao pode ser recebida novamente por webhook.");
            await EventoAutorizado("evt_chargeback_2", "PAYMENT_CHARGEBACK", "pay_ledger_2");
            Check(await service.AplicarEventoConferidoAsync("pay_ledger_2",
                "evt_chargeback_2", "PAYMENT_CHARGEBACK", default),
                "Chargeback registrado no numero de parcela correto.");
            var disputada = await service.ResumirAsync(vinculo.Id, default);
            Check(disputada.ParcelasEmChargeback == 1 && !disputada.TodasRecebidas,
                "Chargeback bloqueia quitacao integral.");
            await EventoAutorizado("evt_confirm_disputa", "PAYMENT_RECEIVED", "pay_ledger_2");
            await Reject(() => service.AplicarEventoConferidoAsync("pay_ledger_2",
                "evt_confirm_disputa", "PAYMENT_RECEIVED", default),
                "Parcela em chargeback nao recebe confirmacao indevida.");
            await EventoAutorizado("evt_confirm_3", "PAYMENT_CONFIRMED", "pay_ledger_3");
            Check(await service.AplicarEventoConferidoAsync("pay_ledger_3",
                "evt_confirm_3", "PAYMENT_CONFIRMED", default),
                "Terceira parcela confirmada individualmente.");
            var final = await service.ResumirAsync(vinculo.Id, default);
            Check(final.ValorRecebido == 33.34m && !final.TodasRecebidas,
                "Mesmo com duas transicoes financeiras nao libera a adesao.");
            var pedido = await db.IntencoesVenda.AsNoTracking().SingleAsync();
            Check(pedido.Status == StatusIntencaoVenda.AguardandoPagamento &&
                await db.AsaasBaixas.CountAsync() == 0,
                "Ledger nunca cria baixa da adesao nem libera carteirinha.");
            Console.WriteLine("Asaas ledger individual: " + _ok + " verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
