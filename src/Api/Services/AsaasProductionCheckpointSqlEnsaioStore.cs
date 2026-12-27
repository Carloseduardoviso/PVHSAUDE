using System.Data;
using Microsoft.Data.SqlClient;
using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

namespace PVHSAUDE.Api.Services;

/// <summary>SQL checkpoint rehearsal only. No runtime registration or production connection.</summary>
public sealed class AsaasProductionCheckpointSqlEnsaioStore : ICheckpointStore
{
    public const string Prefix = "PVHSAUDE_AsaasCheckpointTeste_";
    private readonly string database;
    private readonly Guid identity;

    public AsaasProductionCheckpointSqlEnsaioStore(string database, Guid identity)
    {
        if (!BancoDescartavel(database) || identity == Guid.Empty)
            throw new ArgumentException("CHECKPOINT_FIXTURE_INVALID");
        this.database = database;
        this.identity = identity;
    }

    public static bool BancoDescartavel(string? name) =>
        name is not null && name.StartsWith(Prefix, StringComparison.Ordinal) &&
        Guid.TryParseExact(name[Prefix.Length..], "N", out var id) && id != Guid.Empty;

    public CommitResult Commit(Checkpoint proposed)
    {
        if (Advance(null, proposed).Outcome != CommitResult.Committed)
            return CommitResult.Rejected;
        try
        {
            var cs = new SqlConnectionStringBuilder
            {
                DataSource = @"(localdb)\MSSQLLocalDB", InitialCatalog = database,
                IntegratedSecurity = true, TrustServerCertificate = true,
                ConnectTimeout = 10, Pooling = false
            };
            using var connection = new SqlConnection(cs.ConnectionString);
            connection.Open();
            if (!string.Equals(connection.Database, database, StringComparison.Ordinal))
                return CommitResult.Unavailable;
            using var tx = connection.BeginTransaction(IsolationLevel.Serializable);
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandTimeout = 10;
            // One transaction owns the lock; no process-local synchronization.
            cmd.CommandText = """
                DECLARE @r int;
                EXEC @r=sp_getapplock @Resource='Asaas:Production:CheckpointEnsaio',
                    @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000;
                IF @r<0 THROW 50021,'Checkpoint lock unavailable',1;
                SELECT COUNT_BIG(*) FROM dbo.AsaasCheckpointFixture WITH (UPDLOCK,HOLDLOCK)
                WHERE Id=1 AND IdentityId=@identity
                  AND (SELECT delayed_durability FROM sys.databases WHERE database_id=DB_ID())=0;
                """;
            cmd.Parameters.Add("@identity", SqlDbType.UniqueIdentifier).Value = identity;
            if (cmd.ExecuteScalar() is not long count || count != 1)
                return CommitResult.Unavailable;
            cmd.Parameters.Clear();
            cmd.CommandText = """
                SELECT GrantSha256, Sequence, PayloadSha256, TerminalStop
                FROM dbo.AsaasCheckpointEnsaio WITH (UPDLOCK,HOLDLOCK) WHERE ApprovalId=@id;
                """;
            cmd.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = proposed.ApprovalId;
            Checkpoint? previous = null;
            using (var reader = cmd.ExecuteReader())
            {
                if (reader.Read())
                {
                    previous = new(proposed.ApprovalId, reader.GetString(0), reader.GetInt64(1),
                        reader.GetString(2), reader.GetBoolean(3));
                    if (reader.Read()) return CommitResult.Unavailable;
                }
            }
            var decision = Advance(previous, proposed);
            if (decision.Outcome != CommitResult.Committed || decision.Next is null)
                return CommitResult.Rejected;
            if (previous != decision.Next)
            {
                cmd.CommandText = previous is null
                    ? "INSERT dbo.AsaasCheckpointEnsaio(ApprovalId,GrantSha256,Sequence,PayloadSha256,TerminalStop) VALUES(@id,@grant,@seq,@payload,@stop)"
                    : "UPDATE dbo.AsaasCheckpointEnsaio SET GrantSha256=@grant,Sequence=@seq,PayloadSha256=@payload,TerminalStop=@stop WHERE ApprovalId=@id";
                cmd.Parameters.Add("@grant", SqlDbType.Char, 64).Value = decision.Next.GrantSha256;
                cmd.Parameters.Add("@seq", SqlDbType.BigInt).Value = decision.Next.Sequence;
                cmd.Parameters.Add("@payload", SqlDbType.Char, 64).Value = decision.Next.PayloadSha256;
                cmd.Parameters.Add("@stop", SqlDbType.Bit).Value = decision.Next.TerminalStop;
                if (cmd.ExecuteNonQuery() != 1) return CommitResult.Unavailable;
            }
            tx.Commit();
            return CommitResult.Committed;
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or TimeoutException or IOException)
        {
            // Do not retry ambiguous writes or leak connection details.
            return CommitResult.Unavailable;
        }
    }
}
