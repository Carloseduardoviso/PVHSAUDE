using System.Data;
using Infra.Data.Base;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PVHSAUDE.Domain.Entities;

internal static class AsaasProductionSchemaTests
{
    private const string Flag = "--asaas-production-schema-ensaio";

    public static void RunGuard()
    {
        var name = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        var factory = new ContextDesignFactory();
        using var db = factory.CreateDbContext([Flag, name]);
        var cs = new SqlConnectionStringBuilder(db.Database.GetDbConnection().ConnectionString);
        if (cs.DataSource != @"(localdb)\MSSQLLocalDB" || cs.InitialCatalog != name ||
            !cs.IntegratedSecurity || cs.UserID.Length != 0 || cs.Password.Length != 0 ||
            db.Database.GetDbConnection().State != ConnectionState.Closed)
            throw new Exception("FAIL: factory de schema nao isolada");
        Console.WriteLine("PASS: factory de schema GUID sem credenciais/conexao");
        foreach (var args in new[] { new[] { Flag }, new[] { Flag, "PVHSAUDE" },
            new[] { Flag, name + "_copy" }, new[] { Flag, "PVHSAUDE_AsaasProductionTeste_" + Guid.Empty.ToString("N") },
            new[] { Flag, name, "extra" }, new[] { Flag.ToUpperInvariant(), name }, new[] { Flag + "-typo", name } })
        {
            try { using var ignored = factory.CreateDbContext(args); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: seletor de schema invalido rejeitado"); continue; }
            throw new Exception("FAIL: seletor de schema invalido aceito");
        }
        foreach (var (type, table) in new (Type, string)[]
        {
            (typeof(AsaasProductionEvento), "AsaasProductionEvento"),
            (typeof(AsaasProductionFila), "AsaasProductionFila"),
            (typeof(AsaasProductionDecisao), "AsaasProductionDecisao"),
            (typeof(AsaasProductionLedger), "AsaasProductionLedger"),
            (typeof(AsaasEventoRecepcao), "AsaasEventoRecepcao"),
            (typeof(AsaasEventoFila), "AsaasEventoFila")
        })
        {
            if (db.Model.FindEntityType(type)?.GetTableName() != table)
                throw new Exception("FAIL: modelo de schema segregado");
            Console.WriteLine("PASS: modelo tabela " + table);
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
            try { await action(); }
            catch (SqlException e) when (e.Number is 547 or 2601 or 2627)
            { Console.WriteLine("PASS: " + label); return; }
            throw new Exception("FAIL: " + label);
        }
        var name = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        await using var db = new ContextDesignFactory().CreateDbContext([Flag, name]);
        var identities = (Database: Guid.NewGuid(), Account: Guid.NewGuid());
        var other = Guid.NewGuid();
        var hash = new string('A', 64);
        var lease = Guid.NewGuid();
        var reserve = Guid.NewGuid();
        var request = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var origin = Guid.NewGuid();
        const string id = "evt_schema", id2 = "evt_schema2", pay = "pay_synthetic";
        Task<int> Event(string evt, string environment, Guid dbId, Guid accountId,
            string payloadHash = "", string type = "PAYMENT_RECEIVED") => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO dbo.AsaasProductionEvento (EventoId,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade,Tipo,CobrancaId,PayloadHash,RecebidoEmUtc) VALUES ({evt},{environment},{dbId},{accountId},{type},{pay},{(payloadHash == "" ? hash : payloadHash)},SYSUTCDATETIME())");
        Task<int> Queue(string evt, Guid accountId, string state = "Pendente", int attempts = 0, bool mode = true) =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasProductionFila (EventoId,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade,Tipo,CobrancaId,PayloadHash,Estado,Tentativas,ExigeLedger,EnfileiradoEmUtc,AtualizadoEmUtc) VALUES ({evt},{"Production"},{identities.Database},{accountId},{"PAYMENT_RECEIVED"},{pay},{hash},{state},{attempts},{mode},SYSUTCDATETIME(),SYSUTCDATETIME())");
        Task<int> Decision(string evt, Guid accountId, string status = "RECEIVED", int attempt = 1) =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasProductionDecisao (EventoId,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade,LeaseId,Tipo,CobrancaId,PayloadHash,StatusRemoto,SnapshotHash,ContextHash,Tentativa,RegistradoEmUtc) VALUES ({evt},{"Production"},{identities.Database},{accountId},{lease},{"PAYMENT_RECEIVED"},{pay},{hash},{status},{hash},{hash},{attempt},SYSUTCDATETIME())");
        Task<int> Ledger(string evt, Guid accountId, decimal value, string op = "BAIXA") =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasProductionLedger (EventoId,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade,LeaseId,LeaseAplicacaoId,CobrancaId,ReservaId,SolicitacaoId,ClienteVinculoId,ClienteAsaasId,OrigemTipo,OrigemId,TitularId,Operacao,Valor,Meio,PayloadHash,SnapshotHash,RegistradoEmUtc) VALUES ({evt},{"Production"},{identities.Database},{accountId},{lease},{lease},{pay},{reserve},{request},{customer},{"cus_synthetic"},{"Adesao"},{origin},{(Guid?)null},{op},{value},{"PIX"},{hash},{hash},SYSUTCDATETIME())");
        async Task<bool> Empty() => await db.AsaasProductionEventos.CountAsync() == 0 &&
            await db.AsaasProductionFilas.CountAsync() == 0 && await db.AsaasProductionDecisoes.CountAsync() == 0 &&
            await db.AsaasProductionLedgers.CountAsync() == 0;
        try
        {
            var migrations = db.Database.GetMigrations().ToArray();
            const string previousMigration = "20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas";
            const string productionMigration = "20261226233733_AsaasProductionPersistenciaSegregada";
            const string checkpointMigration = "20261227183000_AsaasProductionCheckpointHistorico";
            Check(migrations.Length==62 && migrations[^1]==checkpointMigration && migrations[^2]==productionMigration &&
                migrations[^3] == previousMigration,
                "Migration aditiva identificada");
            await db.Database.MigrateAsync();
            Check(!db.Database.HasPendingModelChanges() && !(await db.Database.GetPendingMigrationsAsync()).Any(),
                "Snapshot EF sem drift apos aplicar");
            Check(await Empty() && await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS [Value] FROM dbo.AsaasAmbienteBanco").SingleAsync() == 0,
                "Schema novo vazio, marcador nao seedado");
            await Reject(() => Event("evt_bad", "Sandbox", identities.Database, identities.Account), "Ambiente Sandbox bloqueado na tabela Production");
            await Reject(() => Event("evt_bad", "Production", Guid.Empty, identities.Account), "Banco vazio bloqueado");
            await Reject(() => Event("evt_bad", "Production", identities.Database, identities.Database), "Identidades iguais bloqueadas");
            await Reject(() => Event("evt bad", "Production", identities.Database, identities.Account), "Id malformado bloqueado");
            await Reject(() => Event("evt_bad", "Production", identities.Database, identities.Account, "bad"), "Fingerprint invalido bloqueado");
            await Reject(() => Event("evt_hash_lower", "Production", identities.Database, identities.Account, new string('a', 64)),
                "Fingerprint minusculo bloqueado");
            await Reject(() => Event("evt_hash_nonhex", "Production", identities.Database, identities.Account, new string('G', 64)),
                "Fingerprint nao hexadecimal bloqueado");
            Check(await Event("evt_hash_mixed", "Production", identities.Database, identities.Account,
                string.Concat(Enumerable.Repeat("0123456789ABCDEF", 4))) == 1,
                "Fingerprint hexadecimal canonico completo permitido");
            await Reject(() => Event("evt_bad", "Production", identities.Database, identities.Account, type: "PAYMENT_CREATED"), "Evento nao suportado bloqueado");
            Check(await Event(id, "Production", identities.Database, identities.Account) == 1, "Recibo segregado persistido");
            Check(await Event("evt_schema-2", "Production", identities.Database, identities.Account) == 1,
                "Identificador com hifen e underscore permitido");
            await Reject(() => Event("evt_trailing ", "Production", identities.Database, identities.Account),
                "Espaco final no identificador bloqueado");
            await Reject(() => Event("evt_punct!", "Production", identities.Database, identities.Account),
                "Pontuacao fora do alfabeto bloqueada");
            await Reject(() => Event("evt_SCHEMA", "Production", identities.Database, identities.Account), "Alias de evento bloqueado");
            await Reject(() => Queue(id, other), "Fila de outra conta bloqueada por FK");
            await Reject(() => Queue("evt_missing", identities.Account), "Fila sem recibo bloqueada por FK");
            await Reject(() => Queue(id, identities.Account, state: "Reservado"), "Reserva sem lease bloqueada");
            await Reject(() => Queue(id, identities.Account, attempts: 3), "Pendente terminal invalido");
            await Reject(() => Queue(id, identities.Account, mode: false), "Modo nao financeiro bloqueado");
            Check(await Queue(id, identities.Account) == 1, "Fila Production segregada persistida");
            await Reject(() => Decision(id, other), "Decisao de outra conta bloqueada por FK");
            await Reject(() => Decision(id, identities.Account, status: "PENDING"), "Status nao conciliavel bloqueado");
            await Reject(() => Decision(id, identities.Account, attempt: 0), "Tentativa de decisao invalida bloqueada");
            await Reject(() => Ledger(id, identities.Account, 89.90m), "Ledger sem decisao bloqueado por FK");
            Check(await Decision(id, identities.Account) == 1, "Decisao Production segregada persistida");
            await Reject(() => Ledger(id, other, 89.90m), "Ledger de outra conta bloqueado por FK");
            await Reject(() => Ledger(id, identities.Account, -1m), "Valor negativo bloqueado");
            await Reject(() => Ledger(id, identities.Account, 89.90m, "REPLAY"), "Operacao desconhecida bloqueada");
            Check(await Ledger(id, identities.Account, 89.90m) == 1, "Ledger Production segregado persistido");
            _ = await Event(id2, "Production", identities.Database, identities.Account);
            _ = await Queue(id2, identities.Account);
            _ = await Decision(id2, identities.Account);
            await Reject(() => Ledger(id2, identities.Account, 89.90m), "Unicidade cobranca/operacao bloqueia duplicidade");
            Check(await db.AsaasProductionLedgers.CountAsync() == 1 && !await db.AsaasEventos.AnyAsync() &&
                !await db.AsaasEventosRecepcao.AnyAsync() && !await db.AsaasEventosFila.AnyAsync() &&
                !await db.AsaasBaixas.AnyAsync() && !await db.Pagamentos.AnyAsync(),
                "Schema Production nao reutiliza ou altera tabelas operacionais legadas");

            var migrator = db.GetService<IMigrator>();
            try
            {
                await migrator.MigrateAsync(previousMigration);
                throw new Exception("FAIL: rollback com dados deveria bloquear");
            }
            catch (SqlException e) when (e.Number == 51131)
            { Console.WriteLine("PASS: rollback recusa apagar evidencias existentes"); }
            Check(await db.AsaasProductionLedgers.CountAsync() == 1, "Rollback bloqueado preserva dados da fixture");
            // Remocao somente da fixture GUID deste teste, em ordem referencial.
            await db.Database.ExecuteSqlRawAsync("""
                DELETE FROM dbo.AsaasProductionLedger;
                DELETE FROM dbo.AsaasProductionDecisao;
                DELETE FROM dbo.AsaasProductionFila;
                DELETE FROM dbo.AsaasProductionEvento;
                """);
            await migrator.MigrateAsync(previousMigration);
            Check(await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name IN ('AsaasProductionEvento','AsaasProductionFila','AsaasProductionDecisao','AsaasProductionLedger')").SingleAsync() == 0 &&
                await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name IN ('AsaasEventoRecepcao','AsaasEventoFila','AsaasAmbienteBanco')").SingleAsync() == 3,
                "Down retira somente quatro tabelas novas da fixture");
            await migrator.MigrateAsync(checkpointMigration);
            Check(await Empty() && !db.Database.HasPendingModelChanges() && !(await db.Database.GetPendingMigrationsAsync()).Any(),
                "Up novamente recria schema vazio e sincronizado");
            const string checkpointTable = "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name='AsaasProductionCheckpointHistory'";
            const string checkpointProc = "SELECT COUNT(*) AS [Value] FROM sys.procedures WHERE name='AsaasProductionCheckpointCommit'";
            Check(await db.Database.SqlQueryRaw<int>(checkpointTable).SingleAsync()==1 &&
                await db.Database.SqlQueryRaw<int>(checkpointProc).SingleAsync()==1 &&
                await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionCheckpointHistory").SingleAsync()==0,
                "Checkpoint migration installs empty SQL-managed history and procedure");
            var script=migrator.GenerateScript(productionMigration,checkpointMigration,MigrationsSqlGenerationOptions.Idempotent);
            Check(script.Contains("EXEC(N'CREATE PROCEDURE",StringComparison.Ordinal) &&
                script.Contains("AsaasProductionCheckpointHistory",StringComparison.Ordinal) &&
                script.Contains(checkpointMigration,StringComparison.Ordinal),
                "Idempotent checkpoint SQL creates procedure in a separate batch");
            await migrator.MigrateAsync(productionMigration);
            Check(await db.Database.SqlQueryRaw<int>(checkpointTable).SingleAsync()==0 &&
                await db.Database.SqlQueryRaw<int>(checkpointProc).SingleAsync()==0 &&
                await Empty(),"Checkpoint empty Down preserves prior financial schema");
            await migrator.MigrateAsync(checkpointMigration);
            Check(await db.Database.SqlQueryRaw<int>(checkpointTable).SingleAsync()==1 &&
                await db.Database.SqlQueryRaw<int>(checkpointProc).SingleAsync()==1 &&
                !(await db.Database.GetPendingMigrationsAsync()).Any(),"Checkpoint Up reapplies with consistent EF ledger");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.AsaasAmbienteBanco(Id,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade) VALUES(1,{"Production"},{identities.Database},{identities.Account})");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @r int;
                EXEC @r=dbo.AsaasProductionCheckpointCommit {Guid.NewGuid()},{identities.Database},{identities.Account},{hash},1,{hash},1;
                IF @r<>0 THROW 51143,'Fixture commit failed',1;
                """);
            Check(await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionCheckpointHistory WHERE TerminalStop=1").SingleAsync()==1,
                "Migrated procedure records terminal checkpoint");
            try
            {
                await migrator.MigrateAsync(productionMigration);
                throw new Exception("FAIL: checkpoint rollback with evidence should fail");
            }
            catch(SqlException e) when(e.Number==51142)
            { Console.WriteLine("PASS: EF rollback refuses deleting checkpoint evidence"); }
            Check(await db.Database.SqlQueryRaw<int>(checkpointTable).SingleAsync()==1 &&
                await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM dbo.AsaasProductionCheckpointHistory").SingleAsync()==1 &&
                (await db.Database.GetAppliedMigrationsAsync()).Last()==checkpointMigration,
                "Failed rollback retains checkpoint and migration ledger");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
