using PVHSAUDE.Api.Services;
using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

internal static class AsaasProductionDualCheckpointCandidateTests
{
    private sealed class Store : ICheckpointStore
    {
        public Checkpoint? State;
        public bool Offline;
        public bool Throw;
        public int Calls;
        public CommitResult Commit(Checkpoint proposed)
        {
            Calls++;
            if (Throw) throw new IOException("fixture");
            if (Offline) return CommitResult.Unavailable;
            var result = Advance(State, proposed);
            if (result.Outcome == CommitResult.Committed) State = result.Next;
            return result.Outcome;
        }
    }

    public static void Run()
    {
        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        var first = new Checkpoint(Guid.NewGuid(), new string('A',64), 1, new string('B',64), false);
        var stop = first with { Sequence = 2, TerminalStop = true };
        var external = new Store();
        var sql = new Store();
        var dual = new AsaasProductionDualCheckpointCandidate(external, sql);
        Check(dual.Commit(first) == CommitResult.Committed && external.State == first && sql.State == first, "Both stores committed");
        Check(dual.Commit(first) == CommitResult.Committed, "Identical replay");
        Check(dual.Commit(stop) == CommitResult.Committed, "Terminal stop committed");
        sql.State = first;
        var calls = sql.Calls;
        Check(dual.Commit(first) == CommitResult.Rejected && sql.Calls == calls, "Restored SQL cannot accept old checkpoint");
        Check(dual.Commit(stop with { Sequence = 3, TerminalStop = false }) == CommitResult.Rejected, "Revocation cannot be undone");
        external.Offline = true;
        Check(dual.Commit(stop) == CommitResult.Unavailable && sql.Calls == calls, "External outage blocks SQL");
        external.Offline = false;
        external.Throw = true;
        Check(dual.Commit(stop) == CommitResult.Unavailable && sql.Calls == calls, "External exception blocks SQL");
        external.Throw = false;
        sql.Offline = true;
        Check(dual.Commit(stop) == CommitResult.Unavailable && external.State == stop, "Partial failure preserves external state");
        sql.Offline = false;
        Check(dual.Commit(stop) == CommitResult.Committed && sql.State == stop, "Identical retry reconciles SQL");
        Check(dual.Commit(first with { Sequence = 0 }) == CommitResult.Rejected, "Invalid checkpoint refused");
        try { _ = new AsaasProductionDualCheckpointCandidate(sql, sql); throw new Exception("FAIL: same store"); }
        catch (ArgumentException) { Console.WriteLine("PASS: Same instance refused"); }
    }
}
