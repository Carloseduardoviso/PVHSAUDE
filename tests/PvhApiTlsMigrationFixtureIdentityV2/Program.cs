using System.Data;
using System.Data.Common;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Infra.Data.Base;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PVHSAUDE.Infra.Auth.Interface;

namespace PvhApiTlsMigrationFixture;

internal sealed class FixtureFault(string code) : Exception(code)
{
    internal string Code { get; } = code;
}

internal sealed class FixtureInput
{
    private readonly string _password;
    internal string Run { get; }
    internal string SourceId { get; }
    internal string SqlIp { get; }
    internal string ClientIp { get; }
    internal string Endpoint => Run + ".fixture.invalid";
    internal string Database => "PVHBackupSrc_" + SourceId;
    internal string Login => "pvh_tls_migrator_" + Run;
    internal string DataFile => "/var/opt/mssql/data/pvh-src-" + SourceId + ".mdf";
    internal string LogFile => "/var/opt/mssql/data/pvh-src-" + SourceId + ".ldf";
    private FixtureInput(string run, string sourceId, string sqlIp, string clientIp, string password)
    {
        Run = run; SourceId = sourceId; SqlIp = sqlIp; ClientIp = clientIp; _password = password;
    }
    public override string ToString() => "FixtureInput(redacted)";
    internal static FixtureInput Parse(byte[] bytes)
    {
        if (bytes.Length is 0 or > 4096) throw new FixtureFault("INPUT_SIZE");
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new FixtureFault("INPUT_SHAPE");
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var p in json.RootElement.EnumerateObject())
            {
                if (p.Name is not ("run" or "sourceId" or "sqlIp" or "clientIp" or "password")
                    || p.Value.ValueKind != JsonValueKind.String || !values.TryAdd(p.Name, p.Value.GetString()!))
                    throw new FixtureFault("INPUT_SHAPE");
            }
            if (values.Count != 5) throw new FixtureFault("INPUT_SHAPE");
            var run = values["run"]; var source = values["sourceId"]; var sql = values["sqlIp"]; var client = values["clientIp"];
            if (!GuidValid(run) || !GuidValid(source) || run == source) throw new FixtureFault("FIXTURE_GUID");
            if (!PrivateIp(sql) || !PrivateIp(client) || sql == client) throw new FixtureFault("FIXTURE_IPV4");
            var password = values["password"];
            if (!Regex.IsMatch(password, @"\APvh!9a[0-9A-F]{48}\z", RegexOptions.CultureInvariant)) throw new FixtureFault("FIXTURE_PASSWORD");
            return new FixtureInput(run, source, sql, client, password);
        }
        catch (JsonException) { throw new FixtureFault("INPUT_JSON"); }
    }
    private static bool GuidValid(string v) => Regex.IsMatch(v, @"\A[a-f0-9]{32}\z", RegexOptions.CultureInvariant) &&
        Guid.TryParseExact(v, "N", out var g) && g != Guid.Empty;
    internal static bool PrivateIp(string s)
    {
        if (!Regex.IsMatch(s, @"\A(?:0|[1-9][0-9]{0,2})(?:\.(?:0|[1-9][0-9]{0,2})){3}\z", RegexOptions.CultureInvariant)
            || !IPAddress.TryParse(s, out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || address.ToString() != s)
            return false;
        var p = address.GetAddressBytes();
        return p[0] == 10 || (p[0] == 172 && p[1] is >= 16 and <= 31) || (p[0] == 192 && p[1] == 168);
    }
    internal SqlConnectionStringBuilder Connection() => new()
    {
        DataSource = "tcp:" + Endpoint + ",1433",
        InitialCatalog = Database,
        UserID = Login,
        Password = _password,
        Authentication = SqlAuthenticationMethod.SqlPassword,
        Encrypt = SqlConnectionEncryptOption.Mandatory,
        TrustServerCertificate = false,
        IntegratedSecurity = false,
        PersistSecurityInfo = false,
        Pooling = false,
        ConnectRetryCount = 0,
        ConnectTimeout = 5,
        Enlist = false,
        MultipleActiveResultSets = false,
        ApplicationIntent = ApplicationIntent.ReadWrite,
        ApplicationName = "PVH_TLS_MIGRATION_FIXTURE_" + Run
    };
    internal static FixtureInput ReadFixedFile()
    {
        const string path = "/fixture/input.json";
        if (!OperatingSystem.IsLinux()) throw new FixtureFault("LINUX_REQUIRED");
        var dir = new DirectoryInfo("/fixture");
        var file = new FileInfo(path);
        if (!dir.Exists || dir.LinkTarget is not null || dir.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            !file.Exists || file.LinkTarget is not null || file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length is <= 0 or > 4096)
            throw new FixtureFault("INPUT_FILE");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        if (stream.Length is <= 0 or > 4096) throw new FixtureFault("INPUT_SIZE");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new FixtureFault("INPUT_SIZE");
        try { return Parse(bytes); } finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}

internal static class MigrationCatalog
{
    internal static readonly string[] Ordered =
    [
        "20260908174441_CreateBeneficiarios",
        "20260908192720_ConfiguracaoBeneficiarioDependente",
        "20260908195654_IdentificadoresGuid",
        "20260908200527_CadastroPlanos",
        "20260908201046_PlanoValidadeOpcional",
        "20260908203056_CadastroCredenciados",
        "20260908205145_ImagemCredenciado",
        "20260908212245_EspecialidadesProcedimentos",
        "20260908212328_CatalogosRelacionamentos",
        "20260909011106_PlanoEmpresaCredenciada",
        "20260909012625_EmpresaComPlano",
        "20260909132533_CadastroUsuarios",
        "20260909134628_UsuarioAtivo",
        "20260909142913_CadastroBanners",
        "20260909153642_CadastroContatos",
        "20260909173606_PermissoesMenusUsuarios",
        "20260911212124_ConfiguracaoWhatsAppUnica",
        "20260915212512_CadastroEmpresasBeneficiadas",
        "20260915214115_PlanoTipoPessoa",
        "20260915220215_BeneficiarioTipoPessoaEmpresaBeneficiada",
        "20260916012209_IntencoesVenda",
        "20260916100000_PlanoNotificacaoValidade",
        "20260918204952_ContatoNotificacaoSuspensa",
        "20260918210748_IntencaoVendaNotificacaoSuspensa",
        "20260918212506_BeneficiarioCodigo",
        "20260918213332_DependenteCodigo",
        "20260918214500_CorrigirCodigosDependentes",
        "20260918223854_DescontosECredenciadoDesconto",
        "20260919002902_GaleriaImagensCredenciado",
        "20260919011925_CadastroDatasBusca",
        "20260919012459_AjusteDefaultDataCadastro",
        "20260921145033_AdicionaPosicaoBannerPortal",
        "20260922201351_DescontoComoCatalogo",
        "20260924220025_AcessoBeneficiario",
        "20260924222937_AcessoCpfTitularDependente",
        "20260925002320_EmailDependenteELembretes",
        "20261202205527_ConfirmacaoAcessoBeneficiario",
        "20261202212934_RecuperacaoSenhaBeneficiario",
        "20261202213115_AjusteVersaoCredencial",
        "20261203123555_VinculoUsuarioCredenciado",
        "20261203165632_EstruturaFinanceira",
        "20261203172719_AuditoriaCancelamentoFinanceiro",
        "20261205134605_HistoricoAcessoBeneficiario",
        "20261205154924_IntegracaoAsaasEstrutura",
        "20261205175327_IntegracaoAsaasBaixaFinanceira",
        "20261205181516_AsaasClienteTentativaCriacao",
        "20261205182638_AsaasCheckoutPublicoToken",
        "20261207133534_MensageriaWhatsAppOutbox",
        "20261210201456_AsaasAmbienteSegregacao",
        "20261210201510_MenusCredenciamento",
        "20261210201915_CredenciadoMenuDinamico",
        "20261210202914_SincronizaModeloMenus",
        "20261211124844_AsaasEventoRecepcaoGenerica",
        "20261211132215_AsaasWebhookFilaSegura",
        "20261211140831_AsaasWebhookFilaRecuperacao",
        "20261211142019_AsaasWebhookAuditoriaDecisao",
        "20261212171220_AdicionaSnapshotParcelasAsaas20261212",
        "20261212181826_AdicionaControleIndividualParcelasAsaas",
        "20261212201230_AdicionaIntencaoAssinaturaAsaasSandbox",
        "20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas",
        "20261226233733_AsaasProductionPersistenciaSegregada",
        "20261227183000_AsaasProductionCheckpointHistorico",
    ];
    internal const string AllHash = "64F9DB383CED254102CEDEACC6E1A2E640B957B723EA82F71F7B22AD3E66524A";
    internal const string PrefixHash = "0C5148EEAD7300091EE6E76F593615CB164B05502042652BFE4B965D89E1A026";
    internal const int TargetCount = 60;
    internal static string Hash(IEnumerable<string> values) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', values))));
    internal static void AssertCatalog(IReadOnlyList<string> actual)
    {
        if (actual.Count != 62 || Ordered.Length != 62 || !actual.SequenceEqual(Ordered, StringComparer.Ordinal) ||
            Hash(actual) != AllHash || Hash(actual.Take(TargetCount)) != PrefixHash ||
            actual[59] != "20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas" ||
            actual[60] != "20261226233733_AsaasProductionPersistenciaSegregada" ||
            actual[61] != "20261227183000_AsaasProductionCheckpointHistorico")
            throw new FixtureFault("MIGRATION_CATALOG");
    }
    internal static void AssertPending(IReadOnlyList<string> actual)
    {
        if (!actual.SequenceEqual(Ordered.Skip(TargetCount), StringComparer.Ordinal)) throw new FixtureFault("FINAL_PENDING");
    }
    internal static void AssertApplied(IReadOnlyList<string> actual, int completed)
    {
        if (completed is < 0 or > TargetCount || actual.Count != completed ||
            !actual.SequenceEqual(Ordered.Take(completed), StringComparer.Ordinal))
            throw new FixtureFault("MIGRATION_PREFIX");
    }
}

internal static class SqlDiagnostics
{
    private static readonly Dictionary<int,string> Known = new()
    {
        [1934]="SQL_SET_OPTIONS",[102]="SQL_SYNTAX",[156]="SQL_SYNTAX",[207]="SQL_SCHEMA_OBJECT",[208]="SQL_SCHEMA_OBJECT",
        [2714]="SQL_SCHEMA_EXISTS",[3728]="SQL_SCHEMA_CONSTRAINT",[3701]="SQL_SCHEMA_OBJECT",[15248]="SQL_RENAME",
        [547]="SQL_CONSTRAINT",[2601]="SQL_DUPLICATE",[2627]="SQL_DUPLICATE",[229]="SQL_PERMISSION",[262]="SQL_PERMISSION",
        [15151]="SQL_PERMISSION",[18456]="SQL_AUTH",[4060]="SQL_DATABASE",[50001]="SQL_MIGRATION_GUARD",[51000]="SQL_FIXTURE_GUARD",
        [1750]="SQL_CONSTRAINT",[1776]="SQL_CONSTRAINT",[1785]="SQL_CONSTRAINT",[4902]="SQL_SCHEMA_OBJECT",
        [5074]="SQL_DEPENDENCY",[4922]="SQL_DEPENDENCY",[515]="SQL_NULL",[2628]="SQL_TRUNCATION",[1205]="SQL_DEADLOCK",
        [1222]="SQL_LOCK_TIMEOUT",[-2]="SQL_TIMEOUT",[1832]="SQL_DATABASE",[5120]="SQL_DATABASE"
    };
    internal static (string Category, int[] Numbers, bool Unknown) Classify(IEnumerable<int> codes)
    {
        var values = codes.Take(17).ToArray();
        if (values.Length > 16) return ("SQL_ERROR_LIMIT", [], true);
        var distinct = values.Distinct().Order().ToArray();
        var known = distinct.Where(Known.ContainsKey).ToArray();
        var unknown = distinct.Any(n => !Known.ContainsKey(n));
        if (distinct.Length == 0) return ("SQL_FAILURE_OTHER", [], true);
        if (known.Length > 4) return ("SQL_ERROR_LIMIT", [], true);
        if (unknown) return ("SQL_OTHER", known, true);
        if (known.Length == 1) return (Known[known[0]], known, false);
        return ("SQL_MULTIPLE_KNOWN", known, false);
    }
    internal static SqlException? Find(Exception e)
    {
        for (int i = 0; i < 5 && e is not null; i++, e = e.InnerException!)
            if (e is SqlException sql) return sql;
        return null;
    }
    internal static FixtureFault? FindFault(Exception e)
    {
        for (int i = 0; i < 5 && e is not null; i++, e = e.InnerException!)
            if (e is FixtureFault f) return f;
        return null;
    }
}

internal sealed class NoEfReopen : DbConnectionInterceptor
{
    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
        throw new FixtureFault("CONNECTION_REOPEN_DENIED");
    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
        throw new FixtureFault("CONNECTION_REOPEN_DENIED");
}

internal sealed class ExactCommandFence(SqlConnection connection, string database, Guid clientId) : DbCommandInterceptor
{
    internal static bool Forbidden(string sql) => Regex.IsMatch(sql,
        @"(?im)^\s*USE\b|\b(?:CREATE|ALTER|DROP)\s+(?:DATABASE|LOGIN|SERVER)\b|\b(?:BACKUP|RESTORE)\s+(?:DATABASE|LOG)\b|\b(?:OPENROWSET|OPENDATASOURCE|OPENQUERY|sp_addlinkedserver)\b",
        RegexOptions.CultureInvariant);
    private void Check(DbCommand command)
    {
        if (!ReferenceEquals(command.Connection, connection) || connection.State != ConnectionState.Open ||
            connection.ClientConnectionId != clientId || connection.Database != database || Forbidden(command.CommandText))
            throw new FixtureFault("COMMAND_FENCE");
    }
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r) { Check(c); return r; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default) { Check(c); return ValueTask.FromResult(r); }
    public override InterceptionResult<int> NonQueryExecuting(DbCommand c, CommandEventData e, InterceptionResult<int> r) { Check(c); return r; }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<int> r, CancellationToken ct = default) { Check(c); return ValueTask.FromResult(r); }
    public override InterceptionResult<object> ScalarExecuting(DbCommand c, CommandEventData e, InterceptionResult<object> r) { Check(c); return r; }
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<object> r, CancellationToken ct = default) { Check(c); return ValueTask.FromResult(r); }
}

internal sealed class FixtureAccount : IAccount
{
    public Infra.Auth.ProfileManager Current => throw new FixtureFault("APPLICATION_ACCOUNT_DENIED");
    public PVHSAUDE.Infra.Auth.Access Access => throw new FixtureFault("APPLICATION_ACCOUNT_DENIED");
}

internal static class Identity
{
    internal static string ColumnCode(string category, int ordinal)
    {
        if (ordinal < 0 || ordinal >= 35 || category is not ("TYPE" or "NULL" or "VALUE"))
            throw new FixtureFault("SQL_IDENTITY_SHAPE");
        return "SQL_IDENTITY_" + category + "_" + ordinal.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
    }
    internal static Type ExpectedType(int ordinal) => ordinal switch
    {
        0 or 5 or 6 or 7 or 8 or 10 or 11 or 12 => typeof(string),
        >= 1 and < 35 => typeof(int),
        _ => throw new FixtureFault("SQL_IDENTITY_SHAPE")
    };
    internal static void ValidateColumns(DbDataReader reader)
    {
        if (reader.FieldCount != 35) throw new FixtureFault("SQL_IDENTITY_SHAPE");
        for (int i=0; i<35; i++)
        {
            if (reader.GetFieldType(i) != ExpectedType(i)) throw new FixtureFault(ColumnCode("TYPE",i));
            if (reader.IsDBNull(i)) throw new FixtureFault(ColumnCode("NULL",i));
        }
    }
    internal static T ReadValue<T>(DbDataReader reader, int ordinal, Func<int,T> getter)
    {
        if (ExpectedType(ordinal) != typeof(T)) throw new FixtureFault(ColumnCode("TYPE",ordinal));
        try { return getter(ordinal); }
        catch (InvalidCastException) { throw new FixtureFault(ColumnCode("VALUE",ordinal)); }
    }
    private static bool FixedUnexpected(Exception e) => e is not FixtureFault
        && e is not OperationCanceledException && SqlDiagnostics.Find(e) is null;

    internal static async Task SetSession(SqlConnection connection, CancellationToken ct)
    {
        try
        {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 10;
        command.CommandText = """
            SET ANSI_NULLS ON;
            SET ANSI_PADDING ON;
            SET ANSI_WARNINGS ON;
            SET ARITHABORT ON;
            SET CONCAT_NULL_YIELDS_NULL ON;
            SET NUMERIC_ROUNDABORT OFF;
            SET QUOTED_IDENTIFIER ON;
            """;
        await command.ExecuteNonQueryAsync(ct);
        }
        catch(Exception e) when(FixedUnexpected(e)) { throw new FixtureFault("SQL_SET_SESSION_RUNTIME"); }
    }
    internal static async Task<(int DbId,int Spid)> Verify(SqlConnection connection, FixtureInput input, Guid id,
        (int DbId,int Spid)? prior, bool fresh, CancellationToken ct)
    {
        string phase="SQL_IDENTITY_CONNECTION_RUNTIME";
        try
        {
        if (connection.State != ConnectionState.Open || connection.ClientConnectionId == Guid.Empty ||
            connection.ClientConnectionId != id || connection.Database != input.Database)
            throw new FixtureFault("CONNECTION_IDENTITY");
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 10;
        command.CommandText = """
            SET NOCOUNT ON;
            SELECT CONVERT(nvarchar(128),DB_NAME()), CONVERT(int,DB_ID()), TRY_CONVERT(int, SERVERPROPERTY('ProductMajorVersion')),
                CONVERT(int,@@SPID), CONVERT(int,@@TRANCOUNT),
                CONVERT(nvarchar(40),CONNECTIONPROPERTY('net_transport')),
                CONVERT(nvarchar(40),CONNECTIONPROPERTY('auth_scheme')),
                CONVERT(nvarchar(48),CONNECTIONPROPERTY('local_net_address')),
                CONVERT(nvarchar(48),CONNECTIONPROPERTY('client_net_address')),
                TRY_CONVERT(int,CONNECTIONPROPERTY('local_tcp_port')),
                CONVERT(nvarchar(40),c.encrypt_option), CONVERT(nvarchar(128),SUSER_SNAME()), CONVERT(nvarchar(128),ORIGINAL_LOGIN()),
                CONVERT(int,ISNULL(IS_SRVROLEMEMBER('sysadmin'),-1)), CONVERT(int,ISNULL(IS_SRVROLEMEMBER('dbcreator'),-1)),
                CONVERT(int,ISNULL(IS_SRVROLEMEMBER('securityadmin'),-1)),
                CONVERT(int,ISNULL(HAS_PERMS_BY_NAME(NULL,NULL,'CREATE ANY DATABASE'),-1)),
                CONVERT(int,ISNULL(HAS_PERMS_BY_NAME(NULL,NULL,'ALTER ANY DATABASE'),-1)),
                CONVERT(int,ISNULL(HAS_PERMS_BY_NAME(NULL,NULL,'CONTROL SERVER'),-1)),
                CONVERT(int,ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','CONTROL'),-1)),
                CONVERT(int,ISNULL(IS_MEMBER('db_owner'),-1)), CONVERT(int,ISNULL(IS_MEMBER('db_ddladmin'),-1)),
                CONVERT(int,ISNULL(IS_MEMBER('db_datareader'),-1)), CONVERT(int,ISNULL(IS_MEMBER('db_datawriter'),-1)),
                (SELECT COUNT(*) FROM sys.database_files),
                (SELECT COUNT(*) FROM sys.database_files WHERE file_id=1 AND type=0 AND name COLLATE Latin1_General_100_BIN2=N'pvh_fixture_data' AND DATALENGTH(name)=DATALENGTH(N'pvh_fixture_data') AND physical_name COLLATE Latin1_General_100_BIN2=@data AND DATALENGTH(physical_name)=DATALENGTH(@data)),
                (SELECT COUNT(*) FROM sys.database_files WHERE file_id=2 AND type=1 AND name COLLATE Latin1_General_100_BIN2=N'pvh_fixture_log' AND DATALENGTH(name)=DATALENGTH(N'pvh_fixture_log') AND physical_name COLLATE Latin1_General_100_BIN2=@log AND DATALENGTH(physical_name)=DATALENGTH(@log)),
                (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0),
                ISNULL(CONVERT(int,SESSIONPROPERTY('ANSI_NULLS')),-1),
                ISNULL(CONVERT(int,SESSIONPROPERTY('ANSI_PADDING')),-1),
                ISNULL(CONVERT(int,SESSIONPROPERTY('ANSI_WARNINGS')),-1),
                ISNULL(CONVERT(int,SESSIONPROPERTY('ARITHABORT')),-1),
                ISNULL(CONVERT(int,SESSIONPROPERTY('CONCAT_NULL_YIELDS_NULL')),-1),
                ISNULL(CONVERT(int,SESSIONPROPERTY('NUMERIC_ROUNDABORT')),-1),
                ISNULL(CONVERT(int,SESSIONPROPERTY('QUOTED_IDENTIFIER')),-1)
            FROM sys.dm_exec_connections c WHERE c.session_id=@@SPID;
            """;
        phase="SQL_IDENTITY_EXEC_RUNTIME";
        command.Parameters.Add("@data", SqlDbType.NVarChar,260).Value = input.DataFile;
        command.Parameters.Add("@log", SqlDbType.NVarChar,260).Value = input.LogFile;
        await using var reader = await command.ExecuteReaderAsync(ct);
        phase="SQL_IDENTITY_ROW_RUNTIME";
        if (!await reader.ReadAsync(ct)) throw new FixtureFault("SQL_IDENTITY_ROW");
        phase="SQL_IDENTITY_METADATA_RUNTIME";
        ValidateColumns(reader);
        phase="SQL_IDENTITY_VALUE_RUNTIME";
        string S(int index) => ReadValue(reader,index,reader.GetString);
        int N(int index) => ReadValue(reader,index,reader.GetInt32);
        var current=(DbId:N(1),Spid:N(3));
        if (S(0)!=input.Database || current.DbId<=4 || N(2)!=16 || current.Spid<=0 || N(4)!=0 ||
            S(5)!="TCP" || S(6)!="SQL" || S(7)!=input.SqlIp || S(8)!=input.ClientIp || N(9)!=1433 ||
            S(10)!="TRUE" || S(11)!=input.Login || S(12)!=input.Login) throw new FixtureFault("SQL_IDENTITY");
        if (Enumerable.Range(13,8).Any(i=>N(i)!=0) || Enumerable.Range(21,3).Any(i=>N(i)!=1)) throw new FixtureFault("SQL_PRIVILEGE_FENCE");
        if (N(24)!=2 || N(25)!=1 || N(26)!=1 || (fresh && N(27)!=0)) throw new FixtureFault("SQL_FILES_OR_FRESHNESS");
        if (Enumerable.Range(28,5).Any(i=>N(i)!=1) || N(33)!=0 || N(34)!=1) throw new FixtureFault("SQL_SESSION_OPTIONS");
        if (prior.HasValue && prior.Value!=current) throw new FixtureFault("SQL_IDENTITY_CHANGED");
        phase="SQL_IDENTITY_ROW_RUNTIME";
        if (await reader.ReadAsync(ct)) throw new FixtureFault("SQL_IDENTITY_AMBIGUOUS");
        phase="SQL_IDENTITY_DISPOSAL_RUNTIME";
        return current;
        }
        catch(Exception e) when(FixedUnexpected(e)) { throw new FixtureFault(phase); }
    }
}

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.SequenceEqual(new[]{"--self-test"},StringComparer.Ordinal)) return SelfTest.Execute();
        if (!args.SequenceEqual(new[]{"--run-synthetic"},StringComparer.Ordinal)) { Console.WriteLine("PVH_EF_BLOCKED|ARGUMENTS|0|ARGUMENTS_DENIED|none|false"); return 2; }
        string stage="INPUT"; int ordinal=0;
        try
        {
            var input=FixtureInput.ReadFixedFile();
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(12));
            var ct=timeout.Token;
            stage="TLS_CONNECT";
            await using var connection=new SqlConnection(input.Connection().ConnectionString);
            await connection.OpenAsync(ct);
            var clientId=connection.ClientConnectionId;
            stage="SQL_IDENTITY";
            await Identity.SetSession(connection,ct);
            var initial=await Identity.Verify(connection,input,clientId,null,true,ct);
            Console.WriteLine("PVH_EF_IDENTITY_OK");
            var options=new DbContextOptionsBuilder<Context>()
                .UseSqlServer(connection,contextOwnsConnection:false,sqlServerOptionsAction:o=>o.CommandTimeout(90))
                .AddInterceptors(new NoEfReopen(),new ExactCommandFence(connection,input.Database,clientId)).Options;
            await using var db=new Context(options,new FixtureAccount());
            if (!ReferenceEquals(db.Database.GetDbConnection(),connection)) throw new FixtureFault("CONNECTION_IDENTITY");
            stage="CATALOG";
            var migrations=db.Database.GetMigrations().ToArray();
            MigrationCatalog.AssertCatalog(migrations);
            MigrationCatalog.AssertApplied((await db.Database.GetAppliedMigrationsAsync(ct)).ToArray(),0);
            var migrator=db.GetService<IMigrator>();
            for (ordinal=1;ordinal<=MigrationCatalog.TargetCount;ordinal++)
            {
                stage="BEFORE";
                await Identity.Verify(connection,input,clientId,initial,false,ct);
                MigrationCatalog.AssertApplied((await db.Database.GetAppliedMigrationsAsync(ct)).ToArray(),ordinal-1);
                Console.WriteLine($"PVH_API_MIGRATION_{ordinal:000}_BEGIN");
                stage="MIGRATE";
                await migrator.MigrateAsync(migrations[ordinal-1],ct);
                stage="AFTER";
                await Identity.Verify(connection,input,clientId,initial,false,ct);
                MigrationCatalog.AssertApplied((await db.Database.GetAppliedMigrationsAsync(ct)).ToArray(),ordinal);
                Console.WriteLine($"PVH_API_MIGRATION_{ordinal:000}_END");
            }
            ordinal=60;stage="FINAL";
            var pending=(await db.Database.GetPendingMigrationsAsync(ct)).ToArray();
            MigrationCatalog.AssertPending(pending);
            await Identity.Verify(connection,input,clientId,initial,false,ct);
            MigrationCatalog.AssertApplied((await db.Database.GetAppliedMigrationsAsync(ct)).ToArray(),60);
            Console.WriteLine("PVH_EF_MIGRATIONS_OK|60|PENDING_2");
            return 0;
        }
        catch (Exception e)
        {
            var sql=SqlDiagnostics.Find(e);
            if (sql is not null)
            {
                var d=SqlDiagnostics.Classify(sql.Errors.Cast<SqlError>().Select(x=>x.Number));
                Console.WriteLine($"PVH_EF_BLOCKED|{stage}|{ordinal}|{d.Category}|{(d.Numbers.Length==0?"none":string.Join(',',d.Numbers))}|{d.Unknown.ToString().ToLowerInvariant()}");
            }
            else
            {
                var fault=SqlDiagnostics.FindFault(e);
                var code=fault?.Code ?? (e is OperationCanceledException?"CANCELLED":"RUNTIME_OTHER");
                Console.WriteLine($"PVH_EF_BLOCKED|{stage}|{ordinal}|{code}|none|false");
            }
            return 2;
        }
    }
}
