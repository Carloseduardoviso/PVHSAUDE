using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Shared;
using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

namespace PVHSAUDE.Api.Services;

/// <summary>Candidate adapter, not registered in DI. Operational use remains blocked by the runtime gate.</summary>
public sealed class AsaasProductionCheckpointProcedureCandidate : ICheckpointStore
{
    private readonly IConfiguration? config;
    private readonly string? fixture;
    private readonly Guid fixtureDb, fixtureAccount;
    public AsaasProductionCheckpointProcedureCandidate(IConfiguration config) =>
        this.config=config ?? throw new ArgumentNullException(nameof(config));

    private AsaasProductionCheckpointProcedureCandidate(string name,Guid db,Guid account)
    {
        if(!AsaasProductionCheckpointSqlEnsaioStore.BancoDescartavel(name)||db==Guid.Empty||account==Guid.Empty||db==account)
            throw new ArgumentException("CHECKPOINT_FIXTURE_INVALID");
        fixture=name; fixtureDb=db; fixtureAccount=account;
    }

    public static AsaasProductionCheckpointProcedureCandidate ForEnsaio(string name,Guid db,Guid account) =>
        new(name,db,account);

    public CommitResult Commit(Checkpoint proposed)
    {
        if(Advance(null,proposed).Outcome!=CommitResult.Committed) return CommitResult.Rejected;
        try
        {
            SqlConnectionStringBuilder sql;
            Guid db,account;
            if(fixture is not null)
            {
                sql=new(){DataSource=@"(localdb)\MSSQLLocalDB",InitialCatalog=fixture,IntegratedSecurity=true,
                    TrustServerCertificate=true,Pooling=false,ConnectTimeout=10};
                db=fixtureDb; account=fixtureAccount;
            }
            else
            {
                // No connection string lookup or connection before the independent runtime gate.
                if(config is null || !AsaasProductionRuntimePolicy.Avaliar(config).PodeOperar) return CommitResult.Unavailable;
                var server=config["Asaas:Production:DatabaseServer"];
                var catalog=config["Asaas:Production:DatabaseName"];
                if(!AsaasSqlConnectionValidation.TryOperationalTarget(config.GetConnectionString("DefaultConnection"),server,catalog,out var parsed)
                    || parsed is null || parsed.ApplicationIntent!=ApplicationIntent.ReadWrite
                    || AsaasProductionCheckpointSqlEnsaioStore.BancoDescartavel(catalog)
                    || !Guid.TryParse(config["Asaas:DatabaseIdentity"],out db) || db==Guid.Empty
                    || !Guid.TryParse(config["Asaas:Production:AccountIdentity"],out account) || account==Guid.Empty || db==account)
                    return CommitResult.Unavailable;
                sql=parsed;
            }
            using var connection=new SqlConnection(sql.ConnectionString);
            connection.Open();
            if(!string.Equals(connection.DataSource,sql.DataSource,fixture is null?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase)
                || connection.Database!=sql.InitialCatalog) return CommitResult.Unavailable;
            using var cmd=connection.CreateCommand();
            cmd.CommandType=CommandType.StoredProcedure;
            cmd.CommandText="dbo.AsaasProductionCheckpointCommit";
            cmd.CommandTimeout=10;
            cmd.Parameters.Add("@approval",SqlDbType.UniqueIdentifier).Value=proposed.ApprovalId;
            cmd.Parameters.Add("@db",SqlDbType.UniqueIdentifier).Value=db;
            cmd.Parameters.Add("@account",SqlDbType.UniqueIdentifier).Value=account;
            cmd.Parameters.Add("@grant",SqlDbType.VarChar,64).Value=proposed.GrantSha256;
            cmd.Parameters.Add("@sequence",SqlDbType.BigInt).Value=proposed.Sequence;
            cmd.Parameters.Add("@payload",SqlDbType.VarChar,64).Value=proposed.PayloadSha256;
            cmd.Parameters.Add("@stop",SqlDbType.Bit).Value=proposed.TerminalStop;
            var result=cmd.Parameters.Add("@return",SqlDbType.Int); result.Direction=ParameterDirection.ReturnValue;
            cmd.ExecuteNonQuery();
            return result.Value switch {0=>CommitResult.Committed,1=>CommitResult.Rejected,_=>CommitResult.Unavailable};
        }
        catch(Exception e) when(e is SqlException or InvalidOperationException or ArgumentException or TimeoutException or IOException)
        { return CommitResult.Unavailable; }
    }
}
