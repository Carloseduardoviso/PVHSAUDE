using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

// Synthetic declaration only. No connection string, credential, command,
// filesystem access, networking, SQL or operational authorization.
internal sealed record BackupRestoreFixturePlan(
    Guid RunId, Guid SourceId, Guid TargetId, string Endpoint,
    string SourceName, string TargetName, string BackupPath,
    SqlConnectionEncryptOption Encrypt, bool TrustServerCertificate,
    string CaSha256, DateTimeOffset CreatedUtc);

internal sealed record BackupRestoreFixtureReceipt(
    string Phase, Guid ReceiptId, string PlanSha256,
    Guid RunId, Guid SourceId, Guid TargetId, string BackupPath,
    DateTimeOffset ObservedUtc, bool Succeeded, bool TlsChainValidated,
    bool TlsNameValidated, string CaSha256, string CertificateDnsName,
    string? ArtifactSha256, long? ArtifactBytes, string? SchemaSha256,
    bool ChecksumVerified, bool NewProtectedArtifact, bool DestinationWasAbsent,
    bool IntegrityVerified, bool CleanupVerified, bool SourcePreserved);

internal readonly record struct BackupRestoreFixtureAssessment(bool DeclaredFixtureComplete)
{
    public bool OperationalBackupVerified => false;
    public bool TlsActuallyVerified => false;
    public bool CanExecute => false;
}

internal static class SqlBackupRestoreFixturePolicy
{
    private static readonly string[] Phases =
    [
        "SOURCE_ID", "NEW_BACKUP_CHECKSUM", "VERIFYONLY_CHECKSUM",
        "RESTORE_DISTINCT", "INTEGRITY_SCHEMA", "ROLLBACK_CLEANUP"
    ];
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);
    private const long MaxFixtureBytes = 16L * 1024 * 1024 * 1024;

    private static bool CanonicalHash(string? value) =>
        value is { Length: 64 } && value.Any(c => c != '0') &&
        value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    private static bool IsUtc(DateTimeOffset value) => value.Offset == TimeSpan.Zero;

    internal static string? TryPin(BackupRestoreFixturePlan? plan, DateTimeOffset now)
    {
        if (plan is null || !IsUtc(now) || !IsUtc(plan.CreatedUtc) ||
            plan.CreatedUtc > now || now - plan.CreatedUtc > Lifetime ||
            plan.RunId == Guid.Empty || plan.SourceId == Guid.Empty || plan.TargetId == Guid.Empty ||
            plan.RunId == plan.SourceId || plan.RunId == plan.TargetId || plan.SourceId == plan.TargetId ||
            plan.Endpoint != plan.RunId.ToString("N") + ".fixture.invalid" ||
            plan.SourceName != "PVHBackupSrc_" + plan.SourceId.ToString("N") ||
            plan.TargetName != "PVHBackupDst_" + plan.TargetId.ToString("N") ||
            plan.BackupPath != "/var/opt/mssql/backup/pvh-fixture-" + plan.RunId.ToString("N") + ".bak" ||
            plan.TrustServerCertificate || !CanonicalHash(plan.CaSha256))
            return null;

        string encrypt;
        if (SqlConnectionEncryptOption.Mandatory.Equals(plan.Encrypt)) encrypt = "Mandatory";
        else if (SqlConnectionEncryptOption.Strict.Equals(plan.Encrypt)) encrypt = "Strict";
        else return null;

        // All fields preceding canonical serialization are exact, restricted
        // grammar values without the separator. Never serialize configuration
        // or arbitrary user-supplied data. This digest identifies a declaration;
        // it is not a signature, credential, or provenance attestation.
        var canonical = string.Join("|", "PVH-SQL-FIXTURE-PLAN-V1",
            plan.RunId.ToString("N"), plan.SourceId.ToString("N"), plan.TargetId.ToString("N"),
            plan.Endpoint, plan.SourceName, plan.TargetName, plan.BackupPath,
            encrypt, "false", plan.CaSha256, plan.CreatedUtc.UtcTicks.ToString(CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    internal static BackupRestoreFixtureAssessment Evaluate(BackupRestoreFixturePlan? plan,
        BackupRestoreFixtureReceipt?[]? receipts, DateTimeOffset now)
    {
        return new(receipts is { Length: 6 } && ValidDeclaredPrefix(plan,receipts,now));
    }

    // Prefix checks authorize no operation. Reuse the exact declaration policy
    // so an invalid prerequisite cannot permit a later fixture phase.
    internal static bool ValidDeclaredPrefix(BackupRestoreFixturePlan? plan,
        BackupRestoreFixtureReceipt?[]? receipts, DateTimeOffset now)
    {
        var pin = TryPin(plan, now);
        if (pin is null || plan is null || receipts is not { Length: >=1 and <=6 })
            return false;

        var ids = new HashSet<Guid> { plan.RunId, plan.SourceId, plan.TargetId };
        var previous = plan.CreatedUtc;
        string? artifact = null, schema = null;
        long? bytes = null;
        for (var i = 0; i < receipts.Length; i++)
        {
            var r = receipts[i];
            if (r is null || r.Phase != Phases[i] || r.ReceiptId == Guid.Empty || !ids.Add(r.ReceiptId) ||
                r.PlanSha256 != pin || r.RunId != plan.RunId || r.SourceId != plan.SourceId ||
                r.TargetId != plan.TargetId || r.BackupPath != plan.BackupPath ||
                !IsUtc(r.ObservedUtc) || r.ObservedUtc <= previous || r.ObservedUtc > now ||
                !r.Succeeded || !r.TlsChainValidated || !r.TlsNameValidated ||
                r.CaSha256 != plan.CaSha256 || r.CertificateDnsName != plan.Endpoint ||
                r.ChecksumVerified != (i is 1 or 2) ||
                r.NewProtectedArtifact != (i == 1) || r.DestinationWasAbsent != (i == 3) ||
                r.IntegrityVerified != (i == 4) || r.CleanupVerified != (i == 5) ||
                r.SourcePreserved != (i == 5))
                return false;

            previous = r.ObservedUtc;
            if (i == 0)
            {
                if (r.ArtifactSha256 is not null || r.ArtifactBytes is not null ||
                    !CanonicalHash(r.SchemaSha256))
                    return false;
                schema = r.SchemaSha256;
            }
            else
            {
                if (!CanonicalHash(r.ArtifactSha256) || r.ArtifactBytes is not (> 0 and <= MaxFixtureBytes))
                    return false;
                if (i == 1)
                {
                    artifact = r.ArtifactSha256;
                    bytes = r.ArtifactBytes;
                }
                if (r.ArtifactSha256 != artifact || r.ArtifactBytes != bytes ||
                    (i is 4 or 5 ? r.SchemaSha256 != schema : r.SchemaSha256 is not null))
                    return false;
            }
        }
        return true;
    }
}
