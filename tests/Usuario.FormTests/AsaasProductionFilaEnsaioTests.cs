using System.Text;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;

internal static class AsaasProductionFilaEnsaioTests
{
    // Tabela apenas da fixture, sem migration, DI ou worker.
    internal static Task CriarTabelaFilaAsync(Context fixture) =>
        fixture.Database.ExecuteSqlRawAsync("""
                CREATE TABLE dbo.AsaasProductionFilaEnsaio (
                    EventoId nvarchar(150) COLLATE Latin1_General_100_CI_AS NOT NULL PRIMARY KEY
                        REFERENCES dbo.AsaasProductionEventoEnsaio(EventoId),
                    Tipo nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    CobrancaId nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    PayloadHash char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    Estado nvarchar(25) COLLATE Latin1_General_100_BIN2 NOT NULL,
                    Tentativas int NOT NULL CHECK (Tentativas BETWEEN 0 AND 3),
                    LeaseId uniqueidentifier NULL,
                    LeaseAteUtc datetime2 NULL,
                    EnfileiradoEmUtc datetime2 NOT NULL,
                    AtualizadoEmUtc datetime2 NOT NULL,
                    ExigeLedger bit NOT NULL DEFAULT 0,
                    LeaseConclusaoId uniqueidentifier NULL,
                    LeaseDecisaoId uniqueidentifier NULL,
                    CHECK ((ExigeLedger=1 AND Estado='Concluido' AND LeaseConclusaoId IS NOT NULL AND LeaseDecisaoId IS NOT NULL) OR
                        ((ExigeLedger=0 OR Estado<>'Concluido') AND LeaseConclusaoId IS NULL AND LeaseDecisaoId IS NULL)),
                    CHECK ((Estado='Reservado' AND LeaseId IS NOT NULL AND LeaseAteUtc IS NOT NULL) OR
                        (Estado IN ('Pendente','Concluido','FalhaDefinitiva') AND LeaseId IS NULL AND LeaseAteUtc IS NULL))
                );
                """);
    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: " + label); return; }
            throw new Exception("FAIL: " + label);
        }

        var database = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        var dbId = Guid.NewGuid();
        var account = Guid.NewGuid();
        await using var fixture = new Context(options, null!);
        async Task<T> Use<T>(Func<AsaasProductionFilaEnsaioStore, Task<T>> run,
            Guid? identity = null, Guid? conta = null)
        {
            await using var ctx = new Context(options, null!);
            return await run(new AsaasProductionFilaEnsaioStore(ctx, identity ?? dbId, conta ?? account));
        }
        async Task Receive(string id)
        {
            await using var ctx = new Context(options, null!);
            var result = await new AsaasProductionWebhookEnsaioStore(ctx, dbId, account)
                .ReceberAsync(AsaasProductionWebhookEnsaioTests.Token,
                    Encoding.UTF8.GetBytes(AsaasProductionWebhookEnsaioTests.Body.Replace("evt_synthetic", id)), default);
            if (!result) throw new Exception("FAIL: recibo novo");
        }
        Task<bool> Enqueue(string id) => Use(x => x.EnfileirarAsync(id, default));
        Task<AsaasProductionFilaEnsaioReserva?> Reserve() => Use(x => x.ReservarProximoAsync(default));
        Task<bool> Complete(string id, Guid lease) => Use(x => x.ConcluirAsync(id, lease, default));
        Task<bool> Fail(string id, Guid lease) => Use(x => x.FalharAsync(id, lease, default));
        Task<bool> Recover(string id) => Use(x => x.RecuperarExpiradoAsync(id, default));
        Task<string> State(string id) => fixture.Database.SqlQuery<string>(
            $"SELECT Estado AS [Value] FROM dbo.AsaasProductionFilaEnsaio WHERE EventoId={id}").SingleAsync();
        Task<DateTime> Updated(string id) => fixture.Database.SqlQuery<DateTime>(
            $"SELECT AtualizadoEmUtc AS [Value] FROM dbo.AsaasProductionFilaEnsaio WHERE EventoId={id}").SingleAsync();
        Task<int> Expire(string id) => fixture.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.AsaasProductionFilaEnsaio SET LeaseAteUtc=DATEADD(SECOND,-5,SYSUTCDATETIME()) WHERE EventoId={id}");
        const string a = "evt_fila_a", b = "evt_fila_b", c = "evt_fila_c";
        try
        {
            await fixture.Database.MigrateAsync();
            await AsaasProductionWebhookEnsaioTests.CriarTabelaRecepcaoAsync(fixture);
            await CriarTabelaFilaAsync(fixture);
            await Reject(() => Enqueue(a), "Sem marcador nao enfileira");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Sandbox"}, {dbId}, {account})");
            await Reject(() => Enqueue(a), "Marcador Sandbox nao enfileira");
            await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Production' WHERE Id=1");
            await Reject(() => Use(x => x.EnfileirarAsync(a, default), identity: Guid.NewGuid()), "Banco divergente bloqueado");
            await Reject(() => Use(x => x.EnfileirarAsync(a, default), conta: Guid.NewGuid()), "Conta divergente bloqueada");
            await Reject(() => Enqueue(a), "Recibo ausente nao enfileira");
            await Receive(a);
            Check(await Reserve() is null, "Recepcao isolada nao ativa fila automaticamente");
            await Reject(() => Enqueue("evt_fila_A"), "Alias de recibo rejeitado");
            var inserts = await Task.WhenAll(Enqueue(a), Enqueue(a));
            Check(inserts.Count(x => x) == 1 && await State(a) == "Pendente", "Enfileiramento concorrente idempotente");
            var queuedTime = await Updated(a);
            Check(!await Enqueue(a) && await Updated(a) == queuedTime, "Replay de enfileiramento sem UPDATE");
            var leases = await Task.WhenAll(Reserve(), Reserve());
            var lease = leases.Single(x => x is not null)!;
            Check(leases.Count(x => x is not null) == 1 && lease.EventoId == a && lease.Tentativas == 1 &&
                lease.LeaseId != Guid.Empty && await State(a) == "Reservado", "Reserva atomica concede um lease");
            Check(!await Complete(a, Guid.NewGuid()) && !await Fail(a, Guid.NewGuid()) &&
                await State(a) == "Reservado", "Lease incorreto nao altera fila");
            Check(!await Recover(a), "Lease vigente nao pode recuperar");
            Check(await Complete(a, lease.LeaseId) && await State(a) == "Concluido", "Lease vigente conclui somente fila");
            var finishedTime = await Updated(a);
            Check(!await Complete(a, lease.LeaseId) && !await Enqueue(a) && await Updated(a) == finishedTime &&
                await Reserve() is null, "Replay terminal nao reabre nem atualiza");

            await Receive(b);
            Check(await Enqueue(b), "Segundo recibo enfileirado");
            var first = (await Reserve())!;
            await Expire(b);
            Check(!await Complete(b, first.LeaseId) && !await Fail(b, first.LeaseId) &&
                await Reserve() is null, "Lease expirado nao conclui, falha ou reprocessa automaticamente");
            var recoveries = await Task.WhenAll(Recover(b), Recover(b));
            Check(recoveries.Count(x => x) == 1 && await State(b) == "Pendente", "Recuperacao explicita atomica");
            var second = (await Reserve())!;
            Check(second.Tentativas == 2 && second.LeaseId != first.LeaseId &&
                !await Complete(b, first.LeaseId), "Novo lease invalida lease anterior");
            Check(await Fail(b, second.LeaseId) && await State(b) == "Pendente", "Falha valida devolve a pendente");
            var third = (await Reserve())!;
            Check(third.Tentativas == 3 && await Fail(b, third.LeaseId) &&
                await State(b) == "FalhaDefinitiva", "Terceira falha termina fila");
            Check(!await Enqueue(b) && !await Recover(b) && await Reserve() is null, "Terminal falho nunca reabre");

            await Receive(c);
            Check(await Enqueue(c), "Terceiro recibo enfileirado");
            var hash = await fixture.Database.SqlQuery<string>(
                $"SELECT PayloadHash AS [Value] FROM dbo.AsaasProductionEventoEnsaio WHERE EventoId={c}").SingleAsync();
            var differentHash = new string(hash[0] == 'A' ? 'B' : 'A', 64);
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasProductionEventoEnsaio SET PayloadHash={differentHash} WHERE EventoId={c}");
            await Reject(() => Enqueue(c), "Drift do recibo bloqueia replay");
            await Reject(() => Reserve(), "Drift do recibo bloqueia reserva");
            Check(await State(c) == "Pendente", "Drift nao altera estado");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasProductionEventoEnsaio SET PayloadHash={hash} WHERE EventoId={c}");
            var resumed = (await Reserve())!;
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasProductionEventoEnsaio SET PayloadHash={differentHash} WHERE EventoId={c}");
            await Reject(() => Complete(c, resumed.LeaseId), "Drift bloqueia conclusao");
            await Reject(() => Fail(c, resumed.LeaseId), "Drift bloqueia falha");
            await Expire(c);
            await Reject(() => Recover(c), "Drift bloqueia recuperacao");
            Check(await State(c) == "Reservado", "Drift preserva lease para revisao");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasProductionEventoEnsaio SET PayloadHash={hash} WHERE EventoId={c}");
            Check(await Recover(c) && await State(c) == "Pendente", "Recupera somente apos restaurar recibo da fixture");
            var final = (await Reserve())!;
            Check(final.Tentativas == 2 && await Complete(c, final.LeaseId), "Reentrada controlada preserva tentativas");
            const string d = "evt_fila_d", e = "evt_fila_e";
            await Receive(d);
            await Receive(e);
            Check(await Enqueue(e) && await Enqueue(d), "Dois recibos independentes enfileirados");
            await fixture.Database.ExecuteSqlRawAsync("""
                UPDATE dbo.AsaasProductionFilaEnsaio SET EnfileiradoEmUtc='2027-01-01T00:00:00'
                WHERE EventoId IN ('evt_fila_d','evt_fila_e');
                """);
            var ordered = (await Reserve())!;
            Check(ordered.EventoId == d, "Empate de horario reserva em ordem deterministica de id");
            var other = (await Reserve())!;
            Check(other.EventoId == e && !await Complete(e, ordered.LeaseId) &&
                await Complete(e, other.LeaseId), "Leases de eventos distintos nao se confundem");
            Check(await Fail(d, ordered.LeaseId), "Primeira falha do recibo independente");
            var next = (await Reserve())!;
            Check(next.Tentativas == 2 && await Fail(d, next.LeaseId), "Segunda falha preserva contador");
            var expiredThird = (await Reserve())!;
            await Expire(d);
            Check(expiredThird.Tentativas == 3 && await Recover(d) &&
                await State(d) == "FalhaDefinitiva" && await Reserve() is null,
                "Terceiro lease expirado termina fila sem reprocessar");

            Check(await fixture.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionFilaEnsaio").SingleAsync() == 5 &&
                !await fixture.AsaasEventos.AnyAsync() && !await fixture.AsaasEventosFila.AnyAsync() &&
                !await fixture.AsaasEventosRecepcao.AnyAsync() && !await fixture.AsaasBaixas.AnyAsync() &&
                !await fixture.Pagamentos.AnyAsync(), "Apenas fila de ensaio, sem eventos/baixas/pagamentos operacionais");
        }
        finally
        {
            await fixture.Database.EnsureDeletedAsync();
        }
    }
}