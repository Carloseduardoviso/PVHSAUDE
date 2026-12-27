using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

namespace PVHSAUDE.Api.Services;

/// <summary>Pure offline continuity check; not an operational authorization.</summary>
public static class AsaasProductionContinuityCandidate
{
    public enum State { Matched, Divergent, Unavailable }

    // Missing observations are not proof of an empty or newly provisioned store.
    public static State Compare(Checkpoint? authority, Checkpoint? sql)
    {
        if (authority is null || sql is null) return State.Unavailable;
        if (Advance(null, authority).Outcome != CommitResult.Committed ||
            Advance(null, sql).Outcome != CommitResult.Committed)
            return State.Unavailable;
        return authority == sql ? State.Matched : State.Divergent;
    }
}
