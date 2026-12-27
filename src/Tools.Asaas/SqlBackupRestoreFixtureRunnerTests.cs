using Microsoft.Data.SqlClient;

internal static class SqlBackupRestoreFixtureRunnerTests
{
    private static readonly string SqlImage = "sha256:"+new string('a',64);
    private static readonly string ClientImage = "sha256:"+new string('b',64);
    private static readonly string SqlId = new('c',64), ClientId = new('d',64);
    private static readonly DateTimeOffset Created = new(2026,12,26,20,0,0,TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Created.AddMinutes(10);
    private static BackupRestoreFixturePlan Plan()
    {
        var run = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var src = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var dst = Guid.Parse("33333333-3333-4333-8333-333333333333");
        return new(run,src,dst,run.ToString("N")+".fixture.invalid",
            "PVHBackupSrc_"+src.ToString("N"),"PVHBackupDst_"+dst.ToString("N"),
            "/var/opt/mssql/backup/pvh-fixture-"+run.ToString("N")+".bak",
            SqlConnectionEncryptOption.Mandatory,false,new string('C',64),Created);
    }

    private sealed class Fake : IBackupRestoreFixtureTransport
    {
        public List<string> Calls { get; } = [];
        public BackupRestoreFixtureResourceWindow Window = new(
            [new(9L*1024*1024,20,0),new(9L*1024*1024,20,0),new(9L*1024*1024,20,0)],
            50L*1024*1024*1024,true,true,true);
        public Func<BackupRestoreFixtureLease,BackupRestoreFixtureLease>? ChangeLease;
        public Func<FixtureTlsProbe,FixtureTlsResult>? ChangeTls;
        public Func<BackupRestoreFixtureReceipt,BackupRestoreFixtureReceipt?>? ChangeReceipt;
        public string? FailOn;
        public string? OwnershipLossAt;
        public bool Released = true;
        public bool ThrowOnRelease;
        public int OwnerChecks;
        public Action? CancelAfterBackup;

        public BackupRestoreFixtureResourceWindow ReadWindow()
        {
            Calls.Add("WINDOW");
            return Window;
        }

        public BackupRestoreFixtureLease Acquire(BackupRestoreFixturePlan plan,string sqlImage,string clientImage,CancellationToken ct)
        {
            Calls.Add("ACQUIRE");
            var run = plan.RunId.ToString("N");
            var lease = new BackupRestoreFixtureLease(plan.RunId,"pvh-fixture-"+run,
                "pvh-fixture-net-"+run,new string('e',64),"pvh-fixture-data-"+run,SqlId,ClientId,
                sqlImage,clientImage,true,true,true,true);
            return ChangeLease?.Invoke(lease) ?? lease;
        }

        public bool ConfirmOwnershipAndResourceGuard(BackupRestoreFixtureLease lease)
        {
            Calls.Add("CHECK");
            OwnerChecks++;
            return OwnershipLossAt != OwnerChecks.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public FixtureTlsResult Probe(BackupRestoreFixtureLease lease, FixtureTlsProbe probe, CancellationToken ct)
        {
            Calls.Add("TLS_"+probe);
            if (FailOn == "TLS_"+probe) throw new InvalidOperationException("synthetic failure");
            return ChangeTls?.Invoke(probe) ??
                (probe == FixtureTlsProbe.Trusted ? FixtureTlsResult.Accepted : FixtureTlsResult.CertificateRejected);
        }

        public BackupRestoreFixtureReceipt? Execute(BackupRestoreFixtureLease lease,BackupRestoreFixturePlan plan,
            string pin,FixtureBackupRestorePhase phase,CancellationToken ct)
        {
            Calls.Add(phase.ToString());
            if (FailOn == phase.ToString()) throw new InvalidOperationException("synthetic failure");
            int i = (int)phase;
            var receipt = new BackupRestoreFixtureReceipt(phase.ToString(),
                Guid.Parse($"aaaaaaaa-aaaa-4aaa-8aaa-{i+1:D12}"),pin,
                plan.RunId,plan.SourceId,plan.TargetId,plan.BackupPath,Created.AddMinutes(i+1),
                true,true,true,plan.CaSha256,plan.Endpoint,
                i==0?null:new string('A',64),i==0?null:1048576L,
                i is 0 or 4 or 5?new string('B',64):null,
                i is 1 or 2,i==1,i==3,i==4,i==5,i==5);
            if(phase == FixtureBackupRestorePhase.NEW_BACKUP_CHECKSUM) CancelAfterBackup?.Invoke();
            return ChangeReceipt is null ? receipt : ChangeReceipt(receipt);
        }

        public bool ReleaseOwned(BackupRestoreFixtureLease lease)
        {
            Calls.Add("RELEASE");
            if(ThrowOnRelease)throw new InvalidOperationException("synthetic cleanup failure");
            return Released;
        }
    }

    internal static bool Run()
    {
        int count=0,passed=0;
        void Check(string label,bool ok)
        { count++;if(ok)passed++;Console.WriteLine((ok?"PASS: ":"FAIL: ")+label); }
        BackupRestoreFixtureRunAssessment RunWith(Fake f,BackupRestoreFixturePlan? p=null,
            string? sql=null,string? client=null,CancellationToken ct=default) =>
            SqlBackupRestoreFixtureRunner.Run(p??Plan(),sql??SqlImage,client??ClientImage,f,()=>Now,ct);
        bool DeclaredOnly(BackupRestoreFixtureRunAssessment result) =>
            !result.OperationalBackupVerified && !result.TlsActuallyVerified && !result.CanOperate;
        bool StoppedBefore(Fake f,string stage)=>!f.Calls.Contains(stage);
        bool OneRelease(Fake f)=>f.Calls.Count(x=>x=="RELEASE")==1;

        var good = new Fake();var result=RunWith(good);
        Check("success only declared, cleanup and no authority",result.DeclaredFixtureComplete &&
            result.CleanupConfirmed && DeclaredOnly(result) && OneRelease(good));
        Check("strict order with checks before each action",good.Calls.Where(x=>x!="CHECK").SequenceEqual(
            new[]{"WINDOW","ACQUIRE","TLS_UnknownCa","TLS_WrongSan","TLS_Trusted","SOURCE_ID",
                "NEW_BACKUP_CHECKSUM","VERIFYONLY_CHECKSUM","RESTORE_DISTINCT","INTEGRITY_SCHEMA","ROLLBACK_CLEANUP","RELEASE"}) &&
            good.OwnerChecks==9);
        var invalidPlan=new Fake();
        Check("invalid plan before any transport",!RunWith(invalidPlan,Plan() with{TargetName="PVHSAUDE"}).DeclaredFixtureComplete && invalidPlan.Calls.Count==0);
        var invalidDigest=new Fake();
        Check("unpinned SQL tag rejected before transport",!RunWith(invalidDigest,sql:"2022-latest").DeclaredFixtureComplete && invalidDigest.Calls.Count==0);
        var reusedDigest=new Fake();
        Check("same image allowed (isolated containers), distinct IDs required",RunWith(reusedDigest,client:SqlImage).DeclaredFixtureComplete);
        foreach(var (name, modify) in new (string,Func<BackupRestoreFixtureResourceWindow,BackupRestoreFixtureResourceWindow>)[]
        {
            ("missing sample",x=>x with{Samples=[..x.Samples.Take(2)]}),
            ("RAM under 8GiB",x=>x with{Samples=[..x.Samples.Take(2),new(8L*1024*1024-1,20,0)]}),
            ("CPU >=80",x=>x with{Samples=[..x.Samples.Take(2),new(9L*1024*1024,80,0)]}),
            ("active action",x=>x with{Samples=[..x.Samples.Take(2),new(9L*1024*1024,20,1)]}),
            ("invalid negative CPU",x=>x with{Samples=[..x.Samples.Take(2),new(9L*1024*1024,-1,0)]}),
            ("insufficient disk",x=>x with{FreeDiskBytes=1}),
            ("engine inaccessible",x=>x with{LocalEngineVerified=false}),
            ("idle workers not confirmed",x=>x with{IdleWorkersConfirmed=false}),
            ("cache not pinned",x=>x with{CachedImagesVerified=false})
        })
        {
            var f=new Fake();f.Window=modify(f.Window);
            Check(name,!RunWith(f).DeclaredFixtureComplete && StoppedBefore(f,"ACQUIRE"));
        }
        foreach(var (name,modify) in new (string,Func<BackupRestoreFixtureLease,BackupRestoreFixtureLease>)[]
        {
            ("wrong run",x=>x with{RunId=Guid.Empty}),
            ("wrong owner label",x=>x with{OwnerLabel="shared"}),
            ("other network",x=>x with{NetworkName="bridge"}),
            ("other volume",x=>x with{VolumeName="existing"}),
            ("invalid network ID",x=>x with{NetworkId="bridge"}),
            ("network aliases container ID",x=>x with{NetworkId=x.SqlContainerId}),
            ("reused container",x=>x with{ClientContainerId=x.SqlContainerId}),
            ("invalid container ID",x=>x with{SqlContainerId="existing"}),
            ("changed image",x=>x with{ClientImageId="sha256:"+new string('e',64)}),
            ("external network",x=>x with{InternalNetwork=false}),
            ("host bind",x=>x with{NoHostBindings=false}),
            ("shared mount",x=>x with{ExclusiveVolume=false}),
            ("unowned resources",x=>x with{AllResourcesOwned=false})
        })
        {
            var f=new Fake{ChangeLease=modify};var r=RunWith(f);
            Check(name,!r.DeclaredFixtureComplete && StoppedBefore(f,"TLS_UnknownCa") && StoppedBefore(f,"RELEASE"));
        }
        foreach(var probe in new[]{FixtureTlsProbe.UnknownCa,FixtureTlsProbe.WrongSan})
        {
            var f=new Fake{ChangeTls=p=>p==probe?FixtureTlsResult.Accepted:
                (p==FixtureTlsProbe.Trusted?FixtureTlsResult.Accepted:FixtureTlsResult.CertificateRejected)};
            Check("accepted negative TLS "+probe,!RunWith(f).DeclaredFixtureComplete &&
                StoppedBefore(f,"SOURCE_ID") && OneRelease(f));
        }
        var unrelated=new Fake{ChangeTls=p=>FixtureTlsResult.OtherFailure};
        Check("noncertificate error is not negative TLS proof",!RunWith(unrelated).DeclaredFixtureComplete &&
            StoppedBefore(unrelated,"SOURCE_ID") && OneRelease(unrelated));
        var positive=new Fake{ChangeTls=p=>FixtureTlsResult.CertificateRejected};
        Check("trusted client fails closed",!RunWith(positive).DeclaredFixtureComplete &&
            StoppedBefore(positive,"SOURCE_ID") && OneRelease(positive));
        var ownership=new Fake{OwnershipLossAt="6"};
        Check("ownership lost before verify stops before restore",!RunWith(ownership).DeclaredFixtureComplete &&
            StoppedBefore(ownership,"RESTORE_DISTINCT") && OneRelease(ownership));
        var invalidVerify=new Fake{ChangeReceipt=r=>r.Phase=="VERIFYONLY_CHECKSUM"?r with{ArtifactBytes=42}:r};
        Check("mismatched verify receipt refuses restore",!RunWith(invalidVerify).DeclaredFixtureComplete &&
            StoppedBefore(invalidVerify,"RESTORE_DISTINCT") && OneRelease(invalidVerify));
        var invalidSource=new Fake{ChangeReceipt=r=>r.Phase=="SOURCE_ID"?r with{SourceId=Guid.Empty}:r};
        Check("invalid source refuses backup",!RunWith(invalidSource).DeclaredFixtureComplete &&
            StoppedBefore(invalidSource,"NEW_BACKUP_CHECKSUM") && OneRelease(invalidSource));
        var missing=new Fake{ChangeReceipt=r=>r.Phase=="VERIFYONLY_CHECKSUM"?null:r};
        Check("missing receipt refuses continuation",!RunWith(missing).DeclaredFixtureComplete &&
            StoppedBefore(missing,"RESTORE_DISTINCT") && OneRelease(missing));
        foreach(var phase in Enum.GetValues<FixtureBackupRestorePhase>())
        {
            var f=new Fake{FailOn=phase.ToString()};
            Check("exception "+phase,!RunWith(f).DeclaredFixtureComplete && OneRelease(f));
        }
        var failCleanup=new Fake{Released=false};
        result=RunWith(failCleanup);
        Check("release failure not complete",!result.DeclaredFixtureComplete && !result.CleanupConfirmed &&
            DeclaredOnly(result) && OneRelease(failCleanup));
        var throwingRelease=new Fake{ThrowOnRelease=true};
        result=RunWith(throwingRelease);
        Check("release exception bounded and no success",!result.DeclaredFixtureComplete &&
            !result.CleanupConfirmed && DeclaredOnly(result) && OneRelease(throwingRelease));
        var expiredMidRun=new Fake();
        var timed=SqlBackupRestoreFixtureRunner.Run(Plan(),SqlImage,ClientImage,expiredMidRun,
            ()=>expiredMidRun.Calls.Contains("NEW_BACKUP_CHECKSUM")?Created.AddHours(2).AddTicks(1):Now,default);
        Check("expiry after backup stops before verify and releases",!timed.DeclaredFixtureComplete &&
            StoppedBefore(expiredMidRun,"VERIFYONLY_CHECKSUM") && OneRelease(expiredMidRun));
        using var before=new CancellationTokenSource();before.Cancel();
        var cancelledBefore=new Fake();
        Check("cancel before acquire",!RunWith(cancelledBefore,ct:before.Token).DeclaredFixtureComplete &&
            StoppedBefore(cancelledBefore,"ACQUIRE"));
        using var after=new CancellationTokenSource();
        var cancelledAfter=new Fake{CancelAfterBackup=()=>after.Cancel()};
        Check("cancel after backup blocks verify and releases",!RunWith(cancelledAfter,ct:after.Token).DeclaredFixtureComplete &&
            StoppedBefore(cancelledAfter,"VERIFYONLY_CHECKSUM") && OneRelease(cancelledAfter));
        Console.WriteLine($"{(count==passed?"PASS":"FAIL")}: {passed}/{count} synthetic runner checks; no SQL, Docker, or network.");
        return count==passed;
    }
}
