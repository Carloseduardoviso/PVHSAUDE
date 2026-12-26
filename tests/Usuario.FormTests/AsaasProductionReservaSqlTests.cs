using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionReservaSqlTests
{
    public static void RunGuard()
    {
        var name = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        foreach (var (server, nameCandidate, expected) in new (string, string, bool)[]
        {
            (@"(localdb)\MSSQLLocalDB", name, true),
            ("localhost", name, false),
            (@"(localdb)\Other", name, false),
            (@"(localdb)\MSSQLLocalDB", "PVHSAUDE", false),
            (@"(localdb)\MSSQLLocalDB", name + "_copy", false),
            (@"(localdb)\MSSQLLocalDB", "PVHSAUDE_AsaasProductionTeste_" + Guid.Empty.ToString("N"), false),
        })
        {
            if (AsaasProductionReservaEnsaioStore.BancoDescartavel(server, nameCandidate) != expected)
                throw new Exception("FAIL: seletor SQL descartavel");
            Console.WriteLine("PASS: seletor SQL descartavel " + expected);
        }
        // Testa o ponto de entrada real, sem abrir conexao: destino nao descartavel
        // tem de ser rejeitado antes de BeginTransactionAsync, mesmo em Linux.
        var opts = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=example.invalid;Database=" + name + ";Integrated Security=True;Connect Timeout=1").Options;
        using var db = new Context(opts, null!);
        try
        {
            _ = new AsaasProductionReservaEnsaioStore(db, Guid.NewGuid(), Guid.NewGuid())
                .ReservarAdesaoAsync(Guid.NewGuid(), Guid.NewGuid(), 89.90m,
                    new DateTime(2027, 1, 15), "PIX", default).GetAwaiter().GetResult();
            throw new Exception("FAIL: destino externo nao foi bloqueado");
        }
        catch (InvalidOperationException e) when (e.Message == "Ensaio Production exige LocalDB descartavel sem credenciais.")
        {
            if (db.Database.GetDbConnection().State != System.Data.ConnectionState.Closed)
                throw new Exception("FAIL: SQL externo abriu conexao");
            Console.WriteLine("PASS: entrada de reserva barra destino externo antes de SQL");
        }
    }

    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); throw new Exception("FAIL: " + label); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: " + label); }
        }

        var database = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        await using var fixture = new Context(options, null!);
        var dbId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
            Guid.NewGuid(), "Plano ficticio", 89.90m, 0, "", "");
        var vencimento = new DateTime(2027, 1, 15);
        async Task<Guid> Reserve(Guid id, Guid identity, Guid account, decimal value = 89.90m)
        {
            await using var ctx = new Context(options, null!);
            return await new AsaasProductionReservaEnsaioStore(ctx, identity, account)
                .ReservarAdesaoAsync(id, adesao.Id, value, vencimento, "PIX", default);
        }
        async Task<bool> Claim(Guid id)
        {
            await using var ctx = new Context(options, null!);
            return await new AsaasProductionReservaEnsaioStore(ctx, dbId, accountId)
                .PrepararReconciliacaoAsync(id, default);
        }
        try
        {
            await fixture.Database.MigrateAsync();
            await Reject(() => Reserve(Guid.NewGuid(), dbId, accountId), "Sem marcador nao ha reserva");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Sandbox"}, {dbId}, {accountId})");
            await Reject(() => Reserve(Guid.NewGuid(), dbId, accountId), "Marcador Sandbox bloqueia Production");
            await fixture.Database.ExecuteSqlRawAsync(
                "UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Production' WHERE Id=1");
            // Plano persistido e origem financeira sintetica.
            var plano = new Plano("Plano ficticio", null, 89.90m, Periodicidade.Mensal, null);
            adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
                plano.Id, plano.Nome, 89.90m, 0, "", "");
            fixture.AddRange(plano, adesao);
            var cliente = AsaasClienteVinculo.CriarParaAmbiente("Production", null, adesao.Id);
            cliente.VincularCliente("cus_synthetic");
            fixture.Add(cliente);
            await fixture.SaveChangesAsync();
            var id = Guid.NewGuid();
            await Reject(() => Reserve(id, Guid.NewGuid(), accountId), "Marcador de banco divergente bloqueia");
            await Reject(() => Reserve(id, dbId, Guid.NewGuid()), "Marcador de conta divergente bloqueia");
            await Reject(() => Reserve(id, dbId, accountId, 1m), "Valor diferente da adesao bloqueia");
            Check(await fixture.AsaasCobrancas.CountAsync() == 0, "Rejeicoes sem reserva persistida");
            var same = await Task.WhenAll(Reserve(id, dbId, accountId), Reserve(id, dbId, accountId));
            Check(same[0] == same[1], "Reservas simultaneas tem mesmo identificador");
            await Reject(() => Reserve(Guid.NewGuid(), dbId, accountId), "Outra solicitacao da mesma origem bloqueada");
            var claims = await Task.WhenAll(Claim(id), Claim(id));
            Check(claims.Count(x => x) == 1, "Apenas uma transicao duravel para reconciliacao");
            var registro = await fixture.AsaasCobrancas.AsNoTracking().SingleAsync();
            Check(registro.AmbienteAsaas == "Production" && registro.Estado == "ReconciliacaoPendente" &&
                registro.CobrancaAsaasId is null, "Estado Production incerto persistido sem pagamento");
            Check(!await Claim(id), "Reinicio nunca reabre primeira tentativa");
            Check(await fixture.AsaasBaixas.CountAsync() == 0, "Sem baixa financeira");
        }
        finally
        {
            await fixture.Database.EnsureDeletedAsync();
        }
    }
}
