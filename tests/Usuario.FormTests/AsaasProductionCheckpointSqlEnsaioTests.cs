using System.Security.Cryptography;
using System.Text;
using static PVHSAUDE.Api.Services.AsaasProductionAdmissionCandidate;
using Microsoft.Data.SqlClient;
using PVHSAUDE.Api.Services;
using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

internal static class AsaasProductionCheckpointSqlEnsaioTests
{
    public static void Run()
    {
        static void Check(bool ok,string label)
        {
            if (!ok) throw new Exception("FAIL: "+label);
            Console.WriteLine("PASS: "+label);
        }
        var name=AsaasProductionCheckpointSqlEnsaioStore.Prefix+Guid.NewGuid().ToString("N");
        var identity=Guid.NewGuid();
        Check(AsaasProductionCheckpointSqlEnsaioStore.BancoDescartavel(name),"Generated fixture name");
        foreach(var invalid in new[]{"PVHSAUDE","master",name+"_copy",AsaasProductionCheckpointSqlEnsaioStore.Prefix+Guid.Empty.ToString("N")})
            Check(!AsaasProductionCheckpointSqlEnsaioStore.BancoDescartavel(invalid),"Reject non fixture catalog");
        try { _=new AsaasProductionCheckpointSqlEnsaioStore("PVHSAUDE",identity); throw new Exception("FAIL: constructor"); }
        catch(ArgumentException) { Console.WriteLine("PASS: Constructor denies operational database"); }
        using var master=new SqlConnection(@"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True;Pooling=False;Connect Timeout=20");
        master.Open();
        void Execute(SqlConnection connection,string sql)
        {
            using var command=connection.CreateCommand();
            command.CommandText=sql;
            command.CommandTimeout=30;
            command.ExecuteNonQuery();
        }
        var created=false;
        try
        {
            Execute(master,$"CREATE DATABASE [{name}]");
            created=true;
            Execute(master,$"ALTER DATABASE [{name}] SET DELAYED_DURABILITY=DISABLED");
            var cs=new SqlConnectionStringBuilder(master.ConnectionString){InitialCatalog=name};
            using var fixture=new SqlConnection(cs.ConnectionString);
            fixture.Open();
            Execute(fixture,"""
                CREATE TABLE dbo.AsaasCheckpointFixture(Id int NOT NULL PRIMARY KEY CHECK(Id=1),IdentityId uniqueidentifier NOT NULL);
                CREATE TABLE dbo.AsaasCheckpointEnsaio(
                  ApprovalId uniqueidentifier NOT NULL PRIMARY KEY,
                  GrantSha256 char(64) NOT NULL, Sequence bigint NOT NULL CHECK(Sequence>0),
                  PayloadSha256 char(64) NOT NULL, TerminalStop bit NOT NULL);
                """);
            using(var marker=fixture.CreateCommand())
            {
                marker.CommandText="INSERT dbo.AsaasCheckpointFixture VALUES(1,@id)";
                marker.Parameters.AddWithValue("@id",identity);
                marker.ExecuteNonQuery();
            }
            AsaasProductionCheckpointSqlEnsaioStore Store()=>new(name,identity);
            var p=new Checkpoint(Guid.NewGuid(),new string('A',64),1,new string('B',64),false);
            Check(new AsaasProductionCheckpointSqlEnsaioStore(name,Guid.NewGuid()).Commit(p)==CommitResult.Unavailable,"Wrong database identity denied");
            Check(Store().Commit(p with{Sequence=0})==CommitResult.Rejected,"Invalid state refused before SQL");
            Check(Store().Commit(p)==CommitResult.Committed,"Durable initial checkpoint");
            Check(Store().Commit(p)==CommitResult.Committed,"New connection exact replay");
            Check(Store().Commit(p with{PayloadSha256=new string('C',64)})==CommitResult.Rejected,"Conflicting replay denied");
            var advanced=p with{Sequence=2};
            Check(Store().Commit(advanced)==CommitResult.Committed,"Monotonic advance");
            Check(Store().Commit(p)==CommitResult.Rejected,"Old sequence denied after reopen");
            Check(Store().Commit(advanced with{Sequence=3,GrantSha256=new string('D',64)})==CommitResult.Rejected,"Grant digest substitution denied");
            var stopped=advanced with{Sequence=3,TerminalStop=true};
            Check(Store().Commit(stopped)==CommitResult.Committed,"Revocation persisted");
            Check(Store().Commit(stopped with{Sequence=4,TerminalStop=false})==CommitResult.Rejected,"Revocation survives fresh connection");
            Check(Store().Commit(stopped)==CommitResult.Committed,"Exact terminal replay idempotent");
            var q=p with{ApprovalId=Guid.NewGuid()};
            var left=Task.Run(()=>Store().Commit(q));
            var right=Task.Run(()=>Store().Commit(q with{PayloadSha256=new string('E',64)}));
            Task.WaitAll(left,right);
            Check(new[]{left.Result,right.Result}.Count(r=>r==CommitResult.Committed)==1 &&
                new[]{left.Result,right.Result}.Count(r=>r==CommitResult.Rejected)==1,"Concurrent conflicting first writes: exactly one wins");
            var r=p with{ApprovalId=Guid.NewGuid()};
            Execute(fixture,"CREATE TRIGGER dbo.CheckpointFailure ON dbo.AsaasCheckpointEnsaio AFTER INSERT AS THROW 50022,'Synthetic rollback',1;");
            Check(Store().Commit(r)==CommitResult.Unavailable,"SQL failure denied");
            Execute(fixture,"DROP TRIGGER dbo.CheckpointFailure");
            Check(Store().Commit(r)==CommitResult.Committed,"Failed transaction did not leave a checkpoint");
            // Exercise the full signature/control path against the actual SQL transaction.
            string Digest(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            using var opKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var controlKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var now=new DateTimeOffset(2026,12,27,12,0,0,TimeSpan.Zero);
            var target=new Target(Digest("release"),Guid.NewGuid(),Guid.NewGuid(),"account_fixture",Digest("schema"),Digest("config"));
            var evidence=new[]{"BACKUP_RESTORE","DATABASE_IDENTITY","MIGRATION_LEDGER","SQL_TLS","REMOTE_ACCOUNT",
                "SANDBOX_E2E","WEBHOOK","INDEPENDENT_REVIEW","ROLLBACK_PLAN","OPERATOR_APPROVAL"}
                .Select(x=>new Evidence(x,Digest("synthetic:"+x))).ToArray();
            var grant=new Grant(Guid.NewGuid(),target,now.AddMinutes(-1),now.AddMinutes(10),["Emission"],evidence);
            var payload=CanonicalPayload(grant);
            var grantSig=opKey.SignData(payload,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            var active=new Control(grant.ApprovalId,Convert.ToHexString(SHA256.HashData(payload)),1,now.AddSeconds(-5),now.AddSeconds(30),false,false);
            ControlResult Review(Control c)=>AsaasProductionControlCandidate.Evaluate(grant,grantSig,opKey,target,"Emission",now,c,
                controlKey.SignData(CanonicalControlPayload(c),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation),controlKey,Store());
            Check(Review(active) is {EvidenceAccepted:true,PodeOperar:false},"Signed proof integrated with SQL, runtime remains blocked");
            var revoked=active with{Sequence=2,Revoked=true};
            Check(Review(revoked) is {EvidenceAccepted:false,Reason:"CONTROL_STOPPED_OR_REVOKED"},"Signed revocation committed before denial");
            Check(Review(active) is {EvidenceAccepted:false,Reason:"CONTROL_CHECKPOINT_REJECTED_OR_UNAVAILABLE"},"Signed pre-revocation replay denied");
            Check(Review(active with{Sequence=3}) is {EvidenceAccepted:false,PodeOperar:false},"Signed newer active proof cannot revive revoked grant");
            Execute(fixture,"DELETE dbo.AsaasCheckpointFixture");
            Check(Store().Commit(r)==CommitResult.Unavailable,"Missing marker denied");
        }
        finally
        {
            if(created)
            {
                Execute(master,$"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE");
                Execute(master,$"DROP DATABASE [{name}]");
                Console.WriteLine("FIXTURE_DELETED");
            }
        }
    }
}
