using System.Security.Cryptography;
using System.Text;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Candidate for independent approval of an immutable release. Pure validation only:
/// never reads production config, opens SQL or HTTP, provisions a signing key or enables RuntimeEnabled.
/// An independently provisioned operator trust anchor and live revocation/stop enforcement
/// are required before this candidate can be wired into the operational policy.
/// </summary>
public static class AsaasProductionAdmissionCandidate
{
    public sealed record Target(string ReleaseSha256, Guid DatabaseIdentity, Guid AccountIdentity,
        string RemoteAccountId, string SchemaSha256, string ConfigSha256);
    public sealed record Evidence(string Kind, string Sha256);
    public sealed record Grant(Guid ApprovalId, Target Target, DateTimeOffset NotBeforeUtc,
        DateTimeOffset ExpiresUtc, IReadOnlyList<string> Capabilities, IReadOnlyList<Evidence> Evidence);
    public sealed record Result(bool EvidenceAccepted, string Reason)
    {
        public bool PodeOperar => false;
    }

    private static readonly string[] RequiredEvidence =
    [
        "BACKUP_RESTORE", "DATABASE_IDENTITY", "MIGRATION_LEDGER", "SQL_TLS",
        "REMOTE_ACCOUNT", "SANDBOX_E2E", "WEBHOOK", "INDEPENDENT_REVIEW",
        "ROLLBACK_PLAN", "OPERATOR_APPROVAL"
    ];
    private static readonly string[] AllowedCapabilities =
    [
        "Emission", "Ingress", "Worker", "FinancialPosting", "PublicCheckout",
        "MensalidadeCheckout", "SecondVia"
    ];

    private static bool Digest(string? v) => v is { Length:64 } &&
        v.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F') && v.Any(c => c != '0');
    private static bool TargetValid(Target? target) => target is not null &&
        Digest(target.ReleaseSha256) && Digest(target.SchemaSha256) && Digest(target.ConfigSha256) &&
        target.DatabaseIdentity != Guid.Empty && target.AccountIdentity != Guid.Empty &&
        target.DatabaseIdentity != target.AccountIdentity &&
        target.RemoteAccountId is { Length: >0 and <=150 } &&
        !string.Equals(target.RemoteAccountId,"account_synthetic",StringComparison.OrdinalIgnoreCase) &&
        target.RemoteAccountId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    // Canonical binary payload: fixed order and length-prefix strings, no ambiguous concatenation.
    // The test signer and future authorized offline signer use exactly this domain.
    public static byte[] CanonicalPayload(Grant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        if (!TargetValid(grant.Target) || grant.ApprovalId == Guid.Empty ||
            grant.NotBeforeUtc.Offset != TimeSpan.Zero || grant.ExpiresUtc.Offset != TimeSpan.Zero ||
            grant.NotBeforeUtc.Ticks % TimeSpan.TicksPerSecond != 0 || grant.ExpiresUtc.Ticks % TimeSpan.TicksPerSecond != 0 ||
            grant.ExpiresUtc <= grant.NotBeforeUtc || grant.ExpiresUtc-grant.NotBeforeUtc > TimeSpan.FromHours(4) ||
            grant.Capabilities is null || grant.Evidence is null)
            throw new ArgumentException("ADMISSION_GRANT_INVALID");

        var capabilities = grant.Capabilities.ToArray();
        var evidence = grant.Evidence.ToArray();
        if (capabilities.Length is <1 or >7 ||
            capabilities.Any(c => !AllowedCapabilities.Contains(c,StringComparer.Ordinal)) ||
            capabilities.Distinct(StringComparer.Ordinal).Count() != capabilities.Length ||
            evidence.Length != RequiredEvidence.Length ||
            evidence.Any(e => e is null || !RequiredEvidence.Contains(e.Kind,StringComparer.Ordinal) || !Digest(e.Sha256)) ||
            evidence.Select(e => e.Kind).Distinct(StringComparer.Ordinal).Count() != RequiredEvidence.Length ||
            evidence.Select(e => e.Sha256).Distinct(StringComparer.Ordinal).Count() != RequiredEvidence.Length)
            throw new ArgumentException("ADMISSION_EVIDENCE_INVALID");

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("PVHSAUDE.ASAAS.PRODUCTION.ADMISSION.V1");
        writer.Write(grant.ApprovalId.ToString("D"));
        writer.Write(grant.Target.ReleaseSha256);
        writer.Write(grant.Target.DatabaseIdentity.ToString("D"));
        writer.Write(grant.Target.AccountIdentity.ToString("D"));
        writer.Write(grant.Target.RemoteAccountId);
        writer.Write(grant.Target.SchemaSha256);
        writer.Write(grant.Target.ConfigSha256);
        writer.Write(grant.NotBeforeUtc.ToUnixTimeSeconds());
        writer.Write(grant.ExpiresUtc.ToUnixTimeSeconds());
        writer.Write(capabilities.Length);
        foreach(var capability in capabilities.Order(StringComparer.Ordinal)) writer.Write(capability);
        writer.Write(evidence.Length);
        foreach(var receipt in evidence.OrderBy(e => e.Kind,StringComparer.Ordinal))
        {
            writer.Write(receipt.Kind);
            writer.Write(receipt.Sha256);
        }
        writer.Flush();
        return stream.ToArray();
    }

    public static Result Evaluate(Grant? grant, byte[]? signature, ECDsa? trustedOperatorKey,
        Target? expected, string capability, DateTimeOffset nowUtc, bool? emergencyStop,
        bool? revoked)
    {
        Result Deny(string reason) => new(false,reason);
        if (emergencyStop is not false || revoked is not false) return Deny("STOP_OR_REVOCATION_UNVERIFIED");
        if (grant is null || signature is not { Length:64 } || trustedOperatorKey is null)
            return Deny("AUTHORIZATION_MISSING");
        if (!TargetValid(expected) || grant.Target != expected) return Deny("TARGET_MISMATCH");
        if (nowUtc.Offset != TimeSpan.Zero || nowUtc < grant.NotBeforeUtc || nowUtc >= grant.ExpiresUtc)
            return Deny("AUTHORIZATION_OUTSIDE_WINDOW");
        try
        {
            // Snapshot the two caller-provided lists once before verifying and checking scope.
            // No config or remote response can establish this trust anchor by itself.
            var snapshot = grant with
            {
                Capabilities = grant.Capabilities?.ToArray() ?? [],
                Evidence = grant.Evidence?.ToArray() ?? []
            };
            var payload = CanonicalPayload(snapshot);
            if (!snapshot.Capabilities.Contains(capability,StringComparer.Ordinal))
                return Deny("CAPABILITY_NOT_APPROVED");
            if (trustedOperatorKey.KeySize != 256 ||
                trustedOperatorKey.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7" ||
                !trustedOperatorKey.VerifyData(payload,signature,HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                return Deny("SIGNATURE_INVALID");
            return new(true,"SIGNED_EVIDENCE_ACCEPTED_RUNTIME_NO_GO");
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or CryptographicException or NotSupportedException)
        {
            return Deny("AUTHORIZATION_INVALID");
        }
    }
}
