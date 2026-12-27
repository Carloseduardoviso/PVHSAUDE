// Orchestrates a synthetic fixture only through a typed, isolated transport.
// No Docker/SQL/HTTP/commands/credentials or real transport are registered here.
internal sealed record BackupRestoreFixtureResourceSample(long FreeKiB, int CpuPercent, int ActiveActions);
internal sealed record BackupRestoreFixtureResourceWindow(
    BackupRestoreFixtureResourceSample?[] Samples, long FreeDiskBytes,
    bool LocalEngineVerified, bool CachedImagesVerified, bool IdleWorkersConfirmed);

internal sealed record BackupRestoreFixtureLease(
    Guid RunId, string OwnerLabel, string NetworkName, string NetworkId, string VolumeName,
    string SqlContainerId, string ClientContainerId, string SqlImageId, string ClientImageId,
    bool InternalNetwork, bool NoHostBindings, bool ExclusiveVolume, bool AllResourcesOwned);

internal enum FixtureTlsProbe { UnknownCa, WrongSan, Trusted }
internal enum FixtureTlsResult { CertificateRejected, Accepted, OtherFailure }
internal enum FixtureBackupRestorePhase
{
    SOURCE_ID, NEW_BACKUP_CHECKSUM, VERIFYONLY_CHECKSUM,
    RESTORE_DISTINCT, INTEGRITY_SCHEMA, ROLLBACK_CLEANUP
}

internal readonly record struct BackupRestoreFixtureRunAssessment(bool DeclaredFixtureComplete, bool CleanupConfirmed)
{
    public bool OperationalBackupVerified => false;
    public bool TlsActuallyVerified => false;
    public bool CanOperate => false;
}

internal interface IBackupRestoreFixtureTransport
{
    // Real successor must obtain three independent samples with stable,
    // verified idle workers; no declarations supplied through production config.
    BackupRestoreFixtureResourceWindow ReadWindow();

    // Transactional acquisition: partial failure or invalid returned lease must
    // clean only resources actually acquired by this run; runner will never
    // remove an unvalidated lease. No pull, host binds or existing volumes.
    BackupRestoreFixtureLease Acquire(BackupRestoreFixturePlan plan, string sqlImage, string clientImage, CancellationToken ct);

    // Before each effect, recheck exact immutable IDs, ownership, names,
    // bindings, volume, network membership, pinned images and resource gate.
    bool ConfirmOwnershipAndResourceGuard(BackupRestoreFixtureLease lease);
    FixtureTlsResult Probe(BackupRestoreFixtureLease lease, FixtureTlsProbe probe, CancellationToken ct);
    BackupRestoreFixtureReceipt? Execute(BackupRestoreFixtureLease lease, BackupRestoreFixturePlan plan,
        string pin, FixtureBackupRestorePhase phase, CancellationToken ct);

    // Independent bounded cleanup without the cancelled operation token;
    // revalidate all IDs/ownership before removing only run-owned resources,
    // never rely on an unchecked alias or force deletion of external resources.
    bool ReleaseOwned(BackupRestoreFixtureLease lease);
}

internal static class SqlBackupRestoreFixtureRunner
{
    private const long MinimumRamKiB = 8L * 1024 * 1024;
    private const long MinimumDiskBytes = 10L * 1024 * 1024 * 1024;

    private static bool CanonicalDigest(string? value) =>
        value is { Length:64 } && value.Any(c=>c!='0') &&
        value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool PinnedImage(string? value) =>
        value is { Length:71 } && value.StartsWith("sha256:",StringComparison.Ordinal) &&
        CanonicalDigest(value[7..]);

    private static bool ValidWindow(BackupRestoreFixtureResourceWindow? window) =>
        window is { LocalEngineVerified:true, CachedImagesVerified:true, IdleWorkersConfirmed:true } &&
        window.FreeDiskBytes >= MinimumDiskBytes &&
        window.Samples is { Length:3 } &&
        window.Samples.All(s=>s is { CpuPercent:>=0 and <80,ActiveActions:0 } &&
            s.FreeKiB >= MinimumRamKiB);

    private static bool ValidLease(BackupRestoreFixtureLease? lease, BackupRestoreFixturePlan plan,
        string sqlImage, string clientImage)
    {
        var run = plan.RunId.ToString("N");
        return lease is { InternalNetwork:true,NoHostBindings:true,ExclusiveVolume:true,AllResourcesOwned:true } &&
            lease.RunId == plan.RunId &&
            lease.OwnerLabel == "pvh-fixture-"+run &&
            lease.NetworkName == "pvh-fixture-net-"+run &&
            lease.VolumeName == "pvh-fixture-data-"+run &&
            CanonicalDigest(lease.NetworkId) && lease.NetworkId != lease.SqlContainerId && lease.NetworkId != lease.ClientContainerId &&
            CanonicalDigest(lease.SqlContainerId) && CanonicalDigest(lease.ClientContainerId) &&
            lease.SqlContainerId != lease.ClientContainerId &&
            lease.SqlImageId == sqlImage && lease.ClientImageId == clientImage;
    }

    internal static BackupRestoreFixtureRunAssessment Run(BackupRestoreFixturePlan? plan,
        string sqlImage, string clientImage, IBackupRestoreFixtureTransport? transport,
        Func<DateTimeOffset>? utcNow, CancellationToken ct)
    {
        if (transport is null || utcNow is null || plan is null || ct.IsCancellationRequested ||
            !PinnedImage(sqlImage) || !PinnedImage(clientImage))
            return new(false,false);
        BackupRestoreFixtureLease? owned = null;
        bool finished = false, released = false;
        try
        {
            var pin = SqlBackupRestoreFixturePolicy.TryPin(plan,utcNow());
            if (pin is null || !ValidWindow(transport.ReadWindow()) || ct.IsCancellationRequested ||
                SqlBackupRestoreFixturePolicy.TryPin(plan,utcNow()) != pin)
                return new(false,false);

            var candidate = transport.Acquire(plan,sqlImage,clientImage,ct);
            if (!ValidLease(candidate,plan,sqlImage,clientImage))
                return new(false,false);
            owned = candidate;
            finished = RunOwned(transport,owned,plan,pin,utcNow,ct);
        }
        catch (Exception)
        {
            // No exception text, transport details or configuration emitted.
            finished = false;
        }
        finally
        {
            if (owned is not null)
            {
                try { released = transport.ReleaseOwned(owned); }
                catch (Exception) { released = false; }
            }
        }
        try { finished = finished && SqlBackupRestoreFixturePolicy.TryPin(plan,utcNow()) is not null; }
        catch (Exception) { finished = false; }
        return new(finished && released && !ct.IsCancellationRequested,released);
    }

    private static bool RunOwned(IBackupRestoreFixtureTransport transport, BackupRestoreFixtureLease lease,
        BackupRestoreFixturePlan plan,string pin,Func<DateTimeOffset> utcNow,CancellationToken ct)
    {
        bool Guard()
        {
            if (ct.IsCancellationRequested || SqlBackupRestoreFixturePolicy.TryPin(plan,utcNow()) != pin)
                return false;
            return transport.ConfirmOwnershipAndResourceGuard(lease) &&
                !ct.IsCancellationRequested && SqlBackupRestoreFixturePolicy.TryPin(plan,utcNow()) == pin;
        }

        foreach (var probe in new[]{FixtureTlsProbe.UnknownCa,FixtureTlsProbe.WrongSan,FixtureTlsProbe.Trusted})
        {
            if(!Guard()) return false;
            var expected = probe == FixtureTlsProbe.Trusted ? FixtureTlsResult.Accepted : FixtureTlsResult.CertificateRejected;
            if(transport.Probe(lease,probe,ct) != expected) return false;
        }

        var receipts = new List<BackupRestoreFixtureReceipt?>(6);
        foreach(var phase in Enum.GetValues<FixtureBackupRestorePhase>())
        {
            if(!Guard()) return false;
            receipts.Add(transport.Execute(lease,plan,pin,phase,ct));
            if(ct.IsCancellationRequested ||
                !SqlBackupRestoreFixturePolicy.ValidDeclaredPrefix(plan,receipts.ToArray(),utcNow()))
                return false;
        }
        return SqlBackupRestoreFixturePolicy.Evaluate(plan,receipts.ToArray(),utcNow()).DeclaredFixtureComplete;
    }
}
