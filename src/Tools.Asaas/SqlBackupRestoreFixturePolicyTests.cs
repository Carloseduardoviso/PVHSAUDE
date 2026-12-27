using Microsoft.Data.SqlClient;

internal static class SqlBackupRestoreFixturePolicyTests
{
    internal static bool Run()
    {
        var run = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var source = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var target = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var created = new DateTimeOffset(2026,12,26,20,0,0,TimeSpan.Zero);
        var now = created.AddMinutes(10);
        string artifact = new('A',64), schema = new('B',64), ca = new('C',64);
        var plan = new BackupRestoreFixturePlan(run, source, target,
            run.ToString("N")+".fixture.invalid", "PVHBackupSrc_"+source.ToString("N"),
            "PVHBackupDst_"+target.ToString("N"),
            "/var/opt/mssql/backup/pvh-fixture-"+run.ToString("N")+".bak",
            SqlConnectionEncryptOption.Mandatory, false, ca, created);
        int count = 0, passed = 0;
        void Check(string label, bool condition)
        {
            count++;
            if (condition) passed++;
            Console.WriteLine((condition ? "PASS: " : "FAIL: ") + label);
        }
        string? pin = SqlBackupRestoreFixturePolicy.TryPin(plan, now);
        Check("valid isolated plan with explicit Mandatory and no trust bypass", pin is { Length: 64 });
        Check("deterministic plan identity", pin is not null && pin == SqlBackupRestoreFixturePolicy.TryPin(plan, now));
        var strictPin = SqlBackupRestoreFixturePolicy.TryPin(plan with { Encrypt = SqlConnectionEncryptOption.Strict }, now);
        Check("Strict accepted, different plan identity", strictPin is { Length: 64 } && strictPin != pin);
        var invalid = new (string Label, BackupRestoreFixturePlan Plan)[]
        {
            ("empty run", plan with { RunId = Guid.Empty }),
            ("empty source", plan with { SourceId = Guid.Empty }),
            ("same database IDs", plan with { TargetId = source }),
            ("target uses run ID", plan with { TargetId = run }),
            ("source uses run ID", plan with { SourceId = run }),
            ("source production name", plan with { SourceName = "PVHSAUDE" }),
            ("target production name", plan with { TargetName = "PVHSAUDE" }),
            ("target name alias", plan with { TargetName = plan.TargetName.ToLowerInvariant() }),
            ("source and destination same name", plan with { TargetName = plan.SourceName }),
            ("SQL string injection", plan with { TargetName = plan.TargetName + ";DROP DATABASE x" }),
            ("real endpoint refused", plan with { Endpoint = "pvhsaude.com.br" }),
            ("endpoint alias refused", plan with { Endpoint = plan.Endpoint.ToUpperInvariant() }),
            ("unexpected endpoint port refused", plan with { Endpoint = plan.Endpoint + ",1433" }),
            ("relative backup denied", plan with { BackupPath = "fixture.bak" }),
            ("path traversal denied", plan with { BackupPath = "/var/opt/mssql/backup/../fixture.bak" }),
            ("other run backup denied", plan with { BackupPath = "/var/opt/mssql/backup/pvh-fixture-"+source.ToString("N")+".bak" }),
            ("alternate path separator denied", plan with { BackupPath = plan.BackupPath.Replace('/','\\') }),
            ("TLS Optional denied", plan with { Encrypt = SqlConnectionEncryptOption.Optional }),
            ("TLS option null denied", plan with { Encrypt = null! }),
            ("trust bypass refused", plan with { TrustServerCertificate = true }),
            ("strict trust bypass refused", plan with { Encrypt = SqlConnectionEncryptOption.Strict, TrustServerCertificate = true }),
            ("CA hash missing", plan with { CaSha256 = "" }),
            ("CA hash malformed", plan with { CaSha256 = new string('G',64) }),
            ("CA hash zero", plan with { CaSha256 = new string('0',64) }),
            ("CA hash lowercase", plan with { CaSha256 = ca.ToLowerInvariant() }),
            ("future plan", plan with { CreatedUtc = now.AddTicks(1) }),
            ("expired plan", plan with { CreatedUtc = now.AddHours(-2).AddTicks(-1) }),
            ("non UTC timestamp", plan with { CreatedUtc = created.ToOffset(TimeSpan.FromHours(-4)) })
        };
        foreach(var x in invalid)
            Check(x.Label, SqlBackupRestoreFixturePolicy.TryPin(x.Plan, now) is null);
        Check("invalid evaluation UTC", SqlBackupRestoreFixturePolicy.TryPin(plan, now.ToOffset(TimeSpan.FromHours(1))) is null);

        var phases = new[]{"SOURCE_ID", "NEW_BACKUP_CHECKSUM", "VERIFYONLY_CHECKSUM",
            "RESTORE_DISTINCT", "INTEGRITY_SCHEMA", "ROLLBACK_CLEANUP"};
        var receipts = phases.Select((phase,i) => new BackupRestoreFixtureReceipt(
            phase, Guid.Parse($"aaaaaaaa-aaaa-4aaa-8aaa-{i+1:D12}"), pin ?? "",
            run, source, target, plan.BackupPath, created.AddMinutes(i+1),
            true, true, true, ca, plan.Endpoint,
            i == 0 ? null : artifact, i == 0 ? null : 1048576L,
            i is 0 or 4 or 5 ? schema : null,
            i is 1 or 2, i == 1, i == 3, i == 4, i == 5, i == 5)).ToArray();
        bool Accept(BackupRestoreFixturePlan p, BackupRestoreFixtureReceipt[] r, DateTimeOffset t)
            => SqlBackupRestoreFixturePolicy.Evaluate(p,r,t).DeclaredFixtureComplete;
        var result = SqlBackupRestoreFixturePolicy.Evaluate(plan,receipts,now);
        Check("ordered exact lineage declared complete", result.DeclaredFixtureComplete &&
            !result.OperationalBackupVerified && !result.TlsActuallyVerified && !result.CanExecute);
        Check("replay deterministic no authority", result == SqlBackupRestoreFixturePolicy.Evaluate(plan,receipts,now));
        void Reject(string label, int i, Func<BackupRestoreFixtureReceipt,BackupRestoreFixtureReceipt> change)
        {
            var copy = receipts.ToArray();
            copy[i] = change(copy[i]);
            Check(label, !Accept(plan,copy,now));
        }
        Check("missing receipt", !Accept(plan,receipts[..5],now));
        Check("extra receipt", !Accept(plan,[..receipts,receipts[5]],now));
        Check("reordered receipts", !Accept(plan,[receipts[0],receipts[2],receipts[1],..receipts[3..]],now));
        Check("strict plan cannot replay Mandatory receipts", !Accept(plan with { Encrypt = SqlConnectionEncryptOption.Strict },receipts,now));
        Reject("wrong run",2,r=>r with { RunId=source });
        Reject("source lineage mismatch",2,r=>r with { SourceId=target });
        Reject("target lineage mismatch",3,r=>r with { TargetId=source });
        Reject("plan mismatch",2,r=>r with { PlanSha256=artifact });
        Reject("old artifact path",3,r=>r with { BackupPath=plan.BackupPath+".old" });
        Reject("duplicate receipt identifier",3,r=>r with { ReceiptId=receipts[2].ReceiptId });
        Reject("empty receipt identifier",2,r=>r with { ReceiptId=Guid.Empty });
        Reject("nonmonotonic phase",2,r=>r with { ObservedUtc=receipts[1].ObservedUtc });
        Reject("future phase",5,r=>r with { ObservedUtc=now.AddTicks(1) });
        Reject("wrong offset phase",2,r=>r with { ObservedUtc=r.ObservedUtc.ToOffset(TimeSpan.FromHours(1)) });
        Reject("phase failed",2,r=>r with { Succeeded=false });
        Reject("untrusted CA",1,r=>r with { TlsChainValidated=false });
        Reject("incorrect certificate name",3,r=>r with { TlsNameValidated=false });
        Reject("different CA identity",3,r=>r with { CaSha256=schema });
        Reject("different SAN identity",3,r=>r with { CertificateDnsName="other.fixture.invalid" });
        Reject("unverified backup checksum",1,r=>r with { ChecksumVerified=false });
        Reject("unverified VERIFYONLY checksum",2,r=>r with { ChecksumVerified=false });
        Reject("backup exclusivity not established",1,r=>r with { NewProtectedArtifact=false });
        Reject("destination previous existence unknown",3,r=>r with { DestinationWasAbsent=false });
        Reject("restore integrity check not established",4,r=>r with { IntegrityVerified=false });
        Reject("cleanup not established",5,r=>r with { CleanupVerified=false });
        Reject("source preservation unknown",5,r=>r with { SourcePreserved=false });
        Reject("artifact hash tampered",2,r=>r with { ArtifactSha256=schema });
        Reject("artifact size tampered",3,r=>r with { ArtifactBytes=1048577L });
        Reject("schema fingerprint mismatch",4,r=>r with { SchemaSha256=artifact });
        Reject("source changed after cleanup",5,r=>r with { SchemaSha256=artifact });
        Reject("artifact on pre-backup phase",0,r=>r with { ArtifactSha256=artifact, ArtifactBytes=1048576L });
        Reject("unexpected checksum assertion outside checksum phases",5,r=>r with { ChecksumVerified=true });
        Check("expired evidence cannot complete", !Accept(plan,receipts,created.AddHours(2).AddTicks(1)));
        Check("null plan rejected", SqlBackupRestoreFixturePolicy.TryPin(null, now) is null);
        Check("null receipts rejected", !SqlBackupRestoreFixturePolicy.Evaluate(plan,null,now).DeclaredFixtureComplete);
        var missing = receipts.Cast<BackupRestoreFixtureReceipt?>().ToArray();
        missing[4] = null;
        Check("null individual receipt rejected", !SqlBackupRestoreFixturePolicy.Evaluate(plan,missing,now).DeclaredFixtureComplete);
        Reject("receipt aliases run identity",3,r=>r with { ReceiptId=run });
        Reject("first receipt before creation",0,r=>r with { ObservedUtc=created });
        Reject("zero artifact size",1,r=>r with { ArtifactBytes=0 });
        Reject("oversized artifact",1,r=>r with { ArtifactBytes=16L*1024*1024*1024+1 });
        Reject("malformed schema hash",0,r=>r with { SchemaSha256=new string('G',64) });
        Reject("schema on unexpected phase",3,r=>r with { SchemaSha256=schema });
        Reject("unexpected cleanup claim",2,r=>r with { CleanupVerified=true });
        Console.WriteLine($"PASS: {passed}/{count} cenarios declarativos; nenhum SQL, rede ou backup executado.");
        return count == passed;
    }
}
