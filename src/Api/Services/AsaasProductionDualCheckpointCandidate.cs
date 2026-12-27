using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

namespace PVHSAUDE.Api.Services;

/// <summary>Offline candidate only. Requires an independently durable authority.
/// Never register in production until authority identity and recovery are validated.</summary>
public sealed class AsaasProductionDualCheckpointCandidate : ICheckpointStore
{
    private readonly ICheckpointStore authority;
    private readonly ICheckpointStore sql;

    public AsaasProductionDualCheckpointCandidate(ICheckpointStore authority, ICheckpointStore sql)
    {
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(sql);
        if (ReferenceEquals(authority, sql))
            throw new ArgumentException("CHECKPOINT_STORES_MUST_DIFFER");
        this.authority = authority;
        this.sql = sql;
    }

    public CommitResult Commit(Checkpoint proposed)
    {
        if (Advance(null, proposed).Outcome != CommitResult.Committed)
            return CommitResult.Rejected;
        try
        {
            var external = authority.Commit(proposed);
            if (external != CommitResult.Committed)
                return external == CommitResult.Rejected ? CommitResult.Rejected : CommitResult.Unavailable;
            // Never compensate or roll back the independent authority.
            var local = sql.Commit(proposed);
            return local == CommitResult.Committed ? CommitResult.Committed : CommitResult.Unavailable;
        }
        catch (Exception)
        {
            return CommitResult.Unavailable;
        }
    }
}
