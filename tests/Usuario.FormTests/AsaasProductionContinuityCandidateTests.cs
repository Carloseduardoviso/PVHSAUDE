using PVHSAUDE.Api.Services;
using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;
using static PVHSAUDE.Api.Services.AsaasProductionContinuityCandidate;

internal static class AsaasProductionContinuityCandidateTests
{
    public static void Run()
    {
        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        var p = new Checkpoint(Guid.NewGuid(), new string('A',64), 2, new string('B',64), false);
        Check(Compare(p,p) == State.Matched, "Identical records");
        Check(Compare(p,p with { Sequence = 1 }) == State.Divergent, "SQL rollback");
        Check(Compare(p with { Sequence = 1 },p) == State.Divergent, "Authority rollback");
        Check(Compare(p,p with { TerminalStop = true }) == State.Divergent, "Terminal mismatch");
        Check(Compare(p,p with { PayloadSha256 = new string('C',64) }) == State.Divergent, "Payload mismatch");
        Check(Compare(p,p with { GrantSha256 = new string('C',64) }) == State.Divergent, "Grant mismatch");
        Check(Compare(p,p with { ApprovalId = Guid.NewGuid() }) == State.Divergent, "Approval mismatch");
        Check(Compare(null,p) == State.Unavailable, "Missing authority");
        Check(Compare(p,null) == State.Unavailable, "Missing SQL");
        Check(Compare(null,null) == State.Unavailable, "Both missing");
        Check(Compare(p,p with { Sequence = 0 }) == State.Unavailable, "Invalid sequence");
        Check(Compare(p with { PayloadSha256 = "invalid" },p) == State.Unavailable, "Invalid digest");
    }
}
