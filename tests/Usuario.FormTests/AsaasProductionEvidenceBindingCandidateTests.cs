using System.Security.Cryptography;
using System.Text;
using PVHSAUDE.Api.Services;
using static PVHSAUDE.Api.Services.AsaasProductionAdmissionCandidate;
using static PVHSAUDE.Api.Services.AsaasProductionEvidenceBindingCandidate;

internal static class AsaasProductionEvidenceBindingCandidateTests
{
    public static void Run()
    {
        void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static string Digest(byte[] value) => Convert.ToHexString(SHA256.HashData(value));
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var wrongKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var now = new DateTimeOffset(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);
        var target = new Target(Digest("release fixture"u8.ToArray()), Guid.NewGuid(), Guid.NewGuid(),
            "account_fixture", Digest("schema fixture"u8.ToArray()), Digest("config fixture"u8.ToArray()));
        var artifacts = new[] { "BACKUP_RESTORE", "DATABASE_IDENTITY", "MIGRATION_LEDGER", "SQL_TLS",
            "REMOTE_ACCOUNT", "SANDBOX_E2E", "WEBHOOK", "INDEPENDENT_REVIEW", "ROLLBACK_PLAN", "OPERATOR_APPROVAL" }
            .Select(kind => new Artifact(kind, Encoding.UTF8.GetBytes("fixture report: " + kind))).ToArray();
        var grant = new Grant(Guid.NewGuid(), target, now.AddMinutes(-1), now.AddMinutes(30),
            ["Emission", "Ingress"], artifacts.Select(a => new Evidence(a.Kind, Digest(a.Content))).ToArray());
        byte[] Sign(Grant g) => key.SignData(CanonicalPayload(g), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var signature = Sign(grant);
        Result Review(IReadOnlyList<Artifact>? a, Grant? g = null, byte[]? sig = null,
            ECDsa? trust = null, Target? expected = null, string capability = "Ingress",
            DateTimeOffset? clock = null, bool? stop = false, bool? revoked = false) =>
            EvaluateBound(g ?? grant, sig ?? signature, trust ?? key, expected ?? target,
                capability, clock ?? now, stop, revoked, a);
        void Deny(Result r, string label) => Check(!r.EvidenceAccepted && !r.PodeOperar, label);
        Check(Evaluate(grant, signature, key, target, "Ingress", now, false, false).EvidenceAccepted,
            "Signature-only candidate can accept the fixture");
        Deny(Review(null), "Signed digests alone are not observed evidence");
        Check(Review(artifacts) is { EvidenceAccepted: true, PodeOperar: false },
            "All ten observed fixture digests bound; runtime remains NO-GO");
        Check(Review(artifacts.Reverse().ToArray()).EvidenceAccepted, "Artifact ordering is not significant");
        Deny(Review(artifacts[..9]), "Missing artifact");
        Deny(Review([.. artifacts, new Artifact("UNKNOWN", [1])]), "Unexpected extra artifact");
        Deny(Review([.. artifacts[..9], artifacts[0]]), "Duplicate artifact kind");
        Deny(Review([.. artifacts[..9], artifacts[9] with { Kind = "UNKNOWN" }]), "Unknown artifact kind");
        Deny(Review([.. artifacts[..9], artifacts[9] with { Kind = "operator_approval" }]),
            "Noncanonical artifact kind");
        Deny(Review([.. artifacts[..9], artifacts[9] with { Content = [1, 2, 3] }]), "Modified artifact bytes");
        Deny(Review([.. artifacts[..9], artifacts[9] with { Content = artifacts[0].Content }]),
            "Substituted artifact bytes");
        Deny(Review([.. artifacts[..9], artifacts[9] with { Content = null! }]), "Null content");
        Deny(Review([.. artifacts[..9], null!]), "Null artifact");
        // The signature honestly covers the disallowed bytes; these cases must fail on
        // bounds alone rather than accidentally passing due to a digest mismatch.
        var emptyReports = artifacts.ToArray();
        emptyReports[9] = emptyReports[9] with { Content = [] };
        var emptyGrant = grant with { Evidence = emptyReports.Select(a => new Evidence(a.Kind, Digest(a.Content))).ToArray() };
        Deny(Review(emptyReports, emptyGrant, Sign(emptyGrant)), "Signed empty artifact still refused");
        var bigReports = artifacts.ToArray();
        bigReports[9] = bigReports[9] with { Content = new byte[2 * 1024 * 1024 + 1] };
        var bigGrant = grant with { Evidence = bigReports.Select(a => new Evidence(a.Kind, Digest(a.Content))).ToArray() };
        Deny(Review(bigReports, bigGrant, Sign(bigGrant)), "Signed oversized artifact still refused");
        var falseEvidence = grant with { Evidence = [.. grant.Evidence.Take(9),
            new Evidence("OPERATOR_APPROVAL", Digest("different report"u8.ToArray()))] };
        Deny(Review(artifacts, falseEvidence, Sign(falseEvidence)), "Valid signature with unobserved digest");
        var wrongSig = signature.ToArray(); wrongSig[0] ^= 1;
        Deny(Review(artifacts, sig: wrongSig), "Tampered signature");
        Deny(Review(artifacts, trust: wrongKey), "Untrusted signature");
        Deny(Review(artifacts, expected: target with { RemoteAccountId = "other_account" }), "Remote account binding");
        Deny(Review(artifacts, capability: "Worker"), "Capability not approved");
        Deny(Review(artifacts, clock: grant.ExpiresUtc), "Expired grant");
        Deny(Review(artifacts, stop: true), "Emergency stop");
        Deny(Review(artifacts, stop: null), "Unverified emergency stop");
        Deny(Review(artifacts, revoked: true), "Revoked grant");
        Deny(Review(artifacts, revoked: null), "Unverified revocation");
        Check(!AsaasProductionRuntimePolicy.Avaliar(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()).PodeOperar,
            "Permanent runtime gate remains closed");
    }
}
