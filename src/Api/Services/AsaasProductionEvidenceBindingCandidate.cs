using System.Security.Cryptography;
using static PVHSAUDE.Api.Services.AsaasProductionAdmissionCandidate;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Offline review candidate: binds observed, bounded report bytes to the signed grant.
/// It does not discover reports, trust a caller, prove report content, authorize operations,
/// load production configuration, access SQL/HTTP, or change the permanent NO-GO.
/// </summary>
public static class AsaasProductionEvidenceBindingCandidate
{
    // Reports only. Never pass raw database backups, credentials, or personal data here.
    private const int MaxReportBytes = 2 * 1024 * 1024;
    public sealed record Artifact(string Kind, byte[] Content);

    public static Result EvaluateBound(Grant? grant, byte[]? signature, ECDsa? trustedOperatorKey,
        Target? expected, string capability, DateTimeOffset nowUtc, bool? emergencyStop, bool? revoked,
        IReadOnlyList<Artifact>? observed)
    {
        Result Deny(string reason) => new(false, reason);
        if (grant is null || signature is not { Length: 64 } || observed is null)
            return Deny("OBSERVED_EVIDENCE_UNAVAILABLE");

        try
        {
            // Freeze the exact grant lists and signature used for both checks. The Take
            // bounds also reject oversized collections without allocating their full size.
            var snapshot = grant with
            {
                Capabilities = grant.Capabilities?.Take(8).ToArray() ?? [],
                Evidence = grant.Evidence?.Take(11).ToArray() ?? []
            };
            var reviewed = Evaluate(snapshot, signature.ToArray(), trustedOperatorKey, expected,
                capability, nowUtc, emergencyStop, revoked);
            if (!reviewed.EvidenceAccepted) return reviewed;

            var reports = observed.Take(11).ToArray();
            if (reports.Length != snapshot.Evidence.Count)
                return Deny("OBSERVED_EVIDENCE_COUNT_MISMATCH");

            // CanonicalPayload already established exact, unique evidence kinds and hashes
            // in the accepted grant. Remove each matched kind to reject reuse/unknowns.
            var remaining = snapshot.Evidence.ToDictionary(e => e.Kind, e => e.Sha256,
                StringComparer.Ordinal);
            foreach (var report in reports)
            {
                if (report is null || string.IsNullOrEmpty(report.Kind) ||
                    report.Content is not { Length: > 0 and <= MaxReportBytes } ||
                    !remaining.Remove(report.Kind, out var approvedDigest))
                    return Deny("OBSERVED_EVIDENCE_INVALID");

                var digest = Convert.ToHexString(SHA256.HashData(report.Content.ToArray()));
                if (!string.Equals(digest, approvedDigest, StringComparison.Ordinal))
                    return Deny("OBSERVED_EVIDENCE_HASH_MISMATCH");
            }
            if (remaining.Count != 0) return Deny("OBSERVED_EVIDENCE_UNAVAILABLE");
            return new(true, "SIGNED_OBSERVED_EVIDENCE_BOUND_RUNTIME_NO_GO");
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or
            CryptographicException or NotSupportedException or IOException)
        {
            return Deny("OBSERVED_EVIDENCE_REVIEW_FAILED");
        }
    }
}
