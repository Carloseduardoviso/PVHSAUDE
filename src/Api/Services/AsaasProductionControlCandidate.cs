using System.Security.Cryptography;
using System.Text;
using static PVHSAUDE.Api.Services.AsaasProductionAdmissionCandidate;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Second, independently signed control-plane proof. This candidate is intentionally
/// not wired to runtime or registered in DI. A real implementation of the checkpoint
/// contract must atomically persist monotonic state across processes and restarts.
/// </summary>
public static class AsaasProductionControlCandidate
{
    public sealed record Control(Guid ApprovalId,string GrantSha256,long Sequence,
        DateTimeOffset IssuedUtc,DateTimeOffset ExpiresUtc,bool EmergencyStop,bool Revoked);
    public sealed record Checkpoint(Guid ApprovalId,string GrantSha256,long Sequence,
        string PayloadSha256,bool TerminalStop);
    public enum CommitResult { Committed, Rejected, Unavailable }

    public interface ICheckpointStore
    {
        /// <summary>
        /// In one durable atomic transaction, read previously stored state for this
        /// approval and apply Advance. A crash, unavailable store, lock conflict or
        /// ambiguous write must not return Committed. Never reset or expire records.
        /// </summary>
        CommitResult Commit(Checkpoint proposed);
    }

    public sealed record Decision(CommitResult Outcome,Checkpoint? Next);
    public sealed record ControlResult(bool EvidenceAccepted,string Reason)
    {
        public bool PodeOperar => false;
    }

    private static bool Digest(string? v) => v is {Length:64} &&
        v.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F') && v.Any(c=>c!='0');
    private static bool Valid(Checkpoint? p) => p is not null && p.ApprovalId!=Guid.Empty &&
        Digest(p.GrantSha256) && p.Sequence>0 && Digest(p.PayloadSha256);

    // Pure rule for the mandatory transactional implementation. A stopped/revoked
    // grant cannot be resurrected; resuming requires a fresh independently signed grant.
    public static Decision Advance(Checkpoint? previous,Checkpoint proposed)
    {
        Decision Reject()=>new(CommitResult.Rejected,null);
        if(!Valid(proposed)) return Reject();
        if(previous is null) return new(CommitResult.Committed,proposed);
        if(!Valid(previous) || previous.ApprovalId!=proposed.ApprovalId ||
            previous.GrantSha256!=proposed.GrantSha256 || proposed.Sequence<previous.Sequence)
            return Reject();
        if(proposed.Sequence==previous.Sequence)
            return proposed==previous ? new(CommitResult.Committed,previous) : Reject();
        if(previous.TerminalStop && !proposed.TerminalStop) return Reject();
        return new(CommitResult.Committed,proposed);
    }

    public static byte[] CanonicalControlPayload(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if(control.ApprovalId==Guid.Empty || !Digest(control.GrantSha256) || control.Sequence<=0 ||
            control.IssuedUtc.Offset!=TimeSpan.Zero || control.ExpiresUtc.Offset!=TimeSpan.Zero ||
            control.IssuedUtc.Ticks%TimeSpan.TicksPerSecond!=0 || control.ExpiresUtc.Ticks%TimeSpan.TicksPerSecond!=0 ||
            control.ExpiresUtc<=control.IssuedUtc || control.ExpiresUtc-control.IssuedUtc>TimeSpan.FromSeconds(60))
            throw new ArgumentException("CONTROL_INVALID");
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("PVHSAUDE.ASAAS.PRODUCTION.CONTROL.V1");
        writer.Write(control.ApprovalId.ToString("D"));
        writer.Write(control.GrantSha256);
        writer.Write(control.Sequence);
        writer.Write(control.IssuedUtc.ToUnixTimeSeconds());
        writer.Write(control.ExpiresUtc.ToUnixTimeSeconds());
        writer.Write(control.EmergencyStop);
        writer.Write(control.Revoked);
        writer.Flush();
        return stream.ToArray();
    }

    public static ControlResult Evaluate(Grant? grant,byte[]? grantSignature,ECDsa? operatorTrust,
        Target? expected,string capability,DateTimeOffset nowUtc,Control? control,
        byte[]? controlSignature,ECDsa? controlTrust,ICheckpointStore? checkpoint)
    {
        ControlResult Deny(string reason)=>new(false,reason);
        if(grant is null || operatorTrust is null || control is null || controlTrust is null ||
            controlSignature is not {Length:64} || checkpoint is null)
            return Deny("CONTROL_OR_CHECKPOINT_UNAVAILABLE");

        try
        {
            // Isolate mutable input collections, then validate the same snapshot for
            // both grant signature and control grant-fingerprint binding.
            var snapshot=grant with
            {
                Capabilities=grant.Capabilities?.ToArray()??[],
                Evidence=grant.Evidence?.ToArray()??[]
            };
            var review=AsaasProductionAdmissionCandidate.Evaluate(snapshot,grantSignature,operatorTrust,
                expected,capability,nowUtc,false,false);
            if(!review.EvidenceAccepted) return Deny("GRANT_INVALID");
            var grantHash=Convert.ToHexString(SHA256.HashData(CanonicalPayload(snapshot)));
            if(control.ApprovalId!=snapshot.ApprovalId || control.GrantSha256!=grantHash)
                return Deny("CONTROL_GRANT_MISMATCH");
            if(nowUtc.Offset!=TimeSpan.Zero || nowUtc<control.IssuedUtc || nowUtc>=control.ExpiresUtc)
                return Deny("CONTROL_STALE");
            var payload=CanonicalControlPayload(control);
            if(controlTrust.KeySize!=256 ||
                controlTrust.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7" ||
                CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(operatorTrust.ExportSubjectPublicKeyInfo()),
                    SHA256.HashData(controlTrust.ExportSubjectPublicKeyInfo())) ||
                !controlTrust.VerifyData(payload,controlSignature,HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                return Deny("CONTROL_SIGNATURE_INVALID");
            // Persist stop/revocation as well as active observations before returning.
            // A missing/uncertain checkpoint is never evidence of permission.
            var observation=new Checkpoint(control.ApprovalId,grantHash,control.Sequence,
                Convert.ToHexString(SHA256.HashData(payload)),control.EmergencyStop||control.Revoked);
            if(checkpoint.Commit(observation)!=CommitResult.Committed)
                return Deny("CONTROL_CHECKPOINT_REJECTED_OR_UNAVAILABLE");
            if(observation.TerminalStop) return Deny("CONTROL_STOPPED_OR_REVOKED");
            return new(true,"SIGNED_LIVE_CONTROL_ACCEPTED_RUNTIME_NO_GO");
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or
            CryptographicException or NotSupportedException or IOException or TimeoutException)
        {
            return Deny("CONTROL_VALIDATION_FAILED");
        }
    }
}
