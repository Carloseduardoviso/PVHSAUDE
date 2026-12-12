using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelamentoPersistenciaTests
{
    private static int _checks;
    private static void Check(bool ok, string msg)
    {
        if (!ok) throw new Exception("FAIL: " + msg);
        Console.WriteLine("PASS: " + msg); _checks++;
    }
    private static void Reject(Action action, string msg)
    {
        try { action(); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        { Check(true, msg); return; }
        throw new Exception("FAIL: " + msg);
    }
    public static async Task Run()
    {
        var dbname = "PVHSAUDE_Parc_" + Guid.NewGuid().ToString("N")[..10];
        var opts = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + dbname +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(opts, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(await db.Database.CanConnectAsync() && db.Database.GetDbConnection().Database == dbname,
                "Migration nova aplicada exclusivamente em banco SQL temporario.");
            var plano = new Plano("Plano parcelamento", null, 100m, Periodicidade.Mensal, null);
            var adesao = new IntencaoVenda("Teste", "pessoa@example.invalid", "69999999999",
                "529.982.247-25", plano.Id, plano.Nome, plano.Valor, 0, "Endereco teste", "");
            db.AddRange(plano, adesao);
            var reserva = new AsaasCobrancaVinculo(adesao.Id, null, adesao.Id, 100m,
                DateTime.UtcNow.Date.AddDays(7), "CREDIT_CARD");
            db.AsaasCobrancas.Add(reserva);
            await db.SaveChangesAsync();
            var existente = await db.AsaasCobrancas.AsNoTracking().SingleAsync();
            Check(existente.QuantidadeParcelas == 1 && existente.ValorOriginal == 100m &&
                existente.VersaoPoliticaParcelamento is null,
                "Registro avulso mantem quantidade 1 e preco original.");
            reserva.ConfigurarParcelamento(3, 100m, 105m, "politica-teste-v1");
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var snapshot = await db.AsaasCobrancas.SingleAsync();
            Check(snapshot.QuantidadeParcelas == 3 && snapshot.ValorOriginal == 100m &&
                snapshot.Valor == 105m && snapshot.VersaoPoliticaParcelamento == "politica-teste-v1",
                "Quantidade, total final, original e versao persistidos antes do POST.");
            Reject(() => snapshot.ConfigurarParcelamento(4, 100m, 105m, "politica-teste-v2"),
                "Proposta imutavel apos reserva definida.");
            snapshot.MarcarResultadoIncerto();
            Reject(() => snapshot.ConfigurarParcelamento(3, 100m, 105m, "politica-teste-v1"),
                "Resultado incerto nao permite alterar parcelas.");
            snapshot.VincularCobranca("pay_hmlg_test");
            snapshot.VincularParcelamentoAsaas("ins_hmlg_test");
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var final = await db.AsaasCobrancas.AsNoTracking().SingleAsync();
            Check(final.Estado == "Criada" && final.CobrancaAsaasId == "pay_hmlg_test" &&
                final.ParcelamentoAsaasId == "ins_hmlg_test",
                "Identificador do agrupamento Asaas vinculado ao registro persistido.");
            Reject(() => snapshot.VincularParcelamentoAsaas("ins_outro"),
                "Grupo Asaas nao pode ser trocado.");
            var historico = await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM __EFMigrationsHistory WHERE MigrationId = '20261212171220_AdicionaSnapshotParcelasAsaas20261212'")
                .SingleAsync();
            Check(historico == 1, "Nova migration registrada no historico do banco temporario.");
            // A segunda adesao usa a reserva duravel, sem qualquer POST ao Asaas.
            var adesaoParcelada = new IntencaoVenda("Teste Parcelado", "p2@example.invalid",
                "69999999999", "529.982.247-25", plano.Id, plano.Nome, plano.Valor,
                0, "Endereco teste", "");
            db.IntencoesVenda.Add(adesaoParcelada);
            await db.SaveChangesAsync();
            var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> {
                    ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:Enabled"] = "true",
                    ["Asaas:SandboxWritesEnabled"] = "true",
                    ["Asaas:SandboxCheckoutEnabled"] = "true",
                    ["Asaas:Parcelamento:Enabled"] = "true",
                    ["Asaas:Parcelamento:EmissaoSandboxEnabled"] = "true",
                    ["Asaas:ApiKey"] = "$aact_hmlg_mock-sem-valor-real"
                }).Build();
            var store = new AsaasCobrancaReservaStore(db);
            var vencimento = DateTime.UtcNow.Date.AddDays(7);
            var reserva1 = await store.ReservarParcelamentoAdesaoAsync(
                adesaoParcelada.Id, 3, vencimento, "politica-v1", config, default);
            Check(reserva1.QuantidadeParcelas == 3 &&
                reserva1.VersaoPoliticaParcelamento == "politica-v1",
                "Reserva de adesao parcelada gravada antes do envio externo.");
            var reserva2 = await store.ReservarParcelamentoAdesaoAsync(
                adesaoParcelada.Id, 3, vencimento, "politica-v1", config, default);
            Check(reserva1.Id == reserva2.Id && await db.AsaasCobrancas.CountAsync() == 2,
                "Repetir reserva identica nao duplica cobrancas.");
            try
            {
                await store.ReservarParcelamentoAdesaoAsync(
                    adesaoParcelada.Id, 2, vencimento, "politica-v1", config, default);
                throw new Exception("FAIL: Quantidade divergente deveria ser recusada.");
            }
            catch (InvalidOperationException)
            {
                Check(true, "Mudar parcelas apos reserva e bloqueado.");
            }
            try
            {
                await store.PrepararAsync(adesaoParcelada.Id, default);
                throw new Exception("FAIL: Fluxo avulso nao pode enviar reserva parcelada.");
            }
            catch (InvalidOperationException)
            {
                Check(db.AsaasCobrancas.Local.Single(x => x.Id == reserva1.Id).Estado == "Pendente",
                    "Orquestrador avulso rejeita reserva parcelada sem alterar estado.");
            }
            var semOptIn = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> {
                    ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:Parcelamento:Enabled"] = "true"
                }).Build();
            try
            {
                await store.ReservarParcelamentoAdesaoAsync(
                    adesaoParcelada.Id, 3, vencimento, "politica-v1", semOptIn, default);
                throw new Exception("FAIL: Falta de opt-in deveria bloquear reserva.");
            }
            catch (InvalidOperationException)
            {
                Check(true, "Reserva exige flags e chave Sandbox verificadas.");
            }

            Console.WriteLine($"SQL parcelamento: {_checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
