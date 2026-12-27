using System.Security.Cryptography;
using System.Text;
using PVHSAUDE.Api.Services;
using static PVHSAUDE.Api.Services.AsaasProductionAdmissionCandidate;
using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

internal static class AsaasProductionControlCandidateTests
{
    // In-memory ONLY test fixture. Never registered as a production checkpoint store.
    private sealed class FixtureCheckpoint:ICheckpointStore
    {
        public Checkpoint? State;
        public bool Offline;
        public bool Throw;
        public CommitResult Commit(Checkpoint proposed)
        {
            if(Throw) throw new IOException("synthetic");
            if(Offline) return CommitResult.Unavailable;
            var decision=Advance(State,proposed);
            if(decision.Outcome==CommitResult.Committed) State=decision.Next;
            return decision.Outcome;
        }
    }

    public static void Run()
    {
        void Check(bool condition,string label)
        {
            if(!condition) throw new Exception("FAIL: "+label);
            Console.WriteLine("PASS: "+label);
        }
        string Digest(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        using var operatorKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var controlKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var wrong=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var now=new DateTimeOffset(2026,12,27,12,0,0,TimeSpan.Zero);
        var target=new Target(Digest("release"),Guid.NewGuid(),Guid.NewGuid(),"account_fixture",Digest("schema"),Digest("config"));
        var evidence=new[]{"BACKUP_RESTORE","DATABASE_IDENTITY","MIGRATION_LEDGER","SQL_TLS","REMOTE_ACCOUNT",
            "SANDBOX_E2E","WEBHOOK","INDEPENDENT_REVIEW","ROLLBACK_PLAN","OPERATOR_APPROVAL"}
            .Select(x=>new Evidence(x,Digest("synthetic:"+x))).ToArray();
        var grant=new Grant(Guid.NewGuid(),target,now.AddMinutes(-1),now.AddMinutes(10),["Emission"],evidence);
        var grantSignature=operatorKey.SignData(CanonicalPayload(grant),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var grantHash=Convert.ToHexString(SHA256.HashData(CanonicalPayload(grant)));
        var status=new Control(grant.ApprovalId,grantHash,1,now.AddSeconds(-5),now.AddSeconds(30),false,false);
        byte[] Sign(Control c,ECDsa? k=null)=>(k??controlKey).SignData(CanonicalControlPayload(c),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var signed=Sign(status);
        var store=new FixtureCheckpoint();
        ControlResult Review(Control? c,byte[]? signature,ICheckpointStore? s,DateTimeOffset? clock=null,ECDsa? key=null,
            string cap="Emission",byte[]? grantSig=null,Target? expected=null)=>
            AsaasProductionControlCandidate.Evaluate(grant,grantSig??grantSignature,operatorKey,expected??target,cap,clock??now,c,signature,key??controlKey,s);
        void Deny(ControlResult r,string label)=>Check(!r.EvidenceAccepted&&!r.PodeOperar,label);
        Check(Review(status,signed,store) is {EvidenceAccepted:true,PodeOperar:false},"Fresh independent signed control accepted only for review");
        Check(store.State is {Sequence:1,TerminalStop:false},"Checkpoint recorded before acceptance");
        Check(Review(status,signed,store).EvidenceAccepted,"Identical fresh checkpoint may be reused within bounded validity");
        Deny(Review(null,signed,store),"Missing control refused");
        Deny(Review(status,null,store),"Missing control signature refused");
        Deny(Review(status,signed,null),"Missing durable checkpoint provider refused");
        Deny(Review(status,signed,store,clock:status.ExpiresUtc),"Control expiry boundary");
        Deny(Review(status,signed,store,clock:status.IssuedUtc.AddSeconds(-1)),"Future control");
        Deny(Review(status,signed,store,key:wrong),"Wrong control signing key");
        Deny(Review(status,Sign(status,operatorKey),store,key:operatorKey),"Operator key cannot substitute separate control key");
        Deny(Review(status,signed,store,cap:"Worker"),"Unapproved capability");
        Deny(Review(status,signed,store,grantSig:grantSignature[..63]),"Invalid grant refused");
        Deny(Review(status,signed,store,expected:target with{SchemaSha256=Digest("changed schema")}),"Target drift refused");
        var wrongApproval=status with{ApprovalId=Guid.NewGuid()};
        Deny(Review(wrongApproval,Sign(wrongApproval),store),"Other approval ID");
        var wrongHash=status with{GrantSha256=Digest("other grant")};
        Deny(Review(wrongHash,Sign(wrongHash),store),"Other grant hash");
        var newer=status with{Sequence=2};
        Deny(Review(newer,signed,store),"Tampered sequence signature");
        Check(Review(newer,Sign(newer),store).EvidenceAccepted && store.State?.Sequence==2,"Monotonic signed checkpoint advances");
        Deny(Review(status,signed,store),"Older signed sequence refused");
        var conflict=newer with{ExpiresUtc=newer.ExpiresUtc.AddSeconds(1)};
        Deny(Review(conflict,Sign(conflict),store),"Same sequence with different payload refused");
        var stopped=status with{Sequence=3,EmergencyStop=true};
        Deny(Review(stopped,Sign(stopped),store),"Emergency stop recorded and denied");
        Check(store.State is {Sequence:3,TerminalStop:true},"Emergency stop remains terminal for approval");
        Deny(Review(newer,Sign(newer),store),"Pre-stop replay refused");
        var resumed=status with{Sequence=4};
        Deny(Review(resumed,Sign(resumed),store),"Newer active snapshot cannot resurrect stopped approval");
        var revokedStore=new FixtureCheckpoint();
        var revoked=status with{Revoked=true};
        Deny(Review(revoked,Sign(revoked),revokedStore),"Revocation recorded and denied");
        Check(revokedStore.State?.TerminalStop==true,"Revocation remains terminal");
        Deny(Review(newer,Sign(newer),revokedStore),"Revoked approval cannot resume");
        Deny(Review(status,signed,new FixtureCheckpoint{Offline=true}),"Checkpoint outage denied");
        Deny(Review(status,signed,new FixtureCheckpoint{Throw=true}),"Checkpoint IO error denied");
        var invalid=status with{ExpiresUtc=now.AddMinutes(5)};
        Deny(Review(invalid,signed,new FixtureCheckpoint()),"Excessive control lifetime refused");
        Check(Advance(null,new Checkpoint(Guid.Empty,grantHash,1,Digest("payload"),false)).Outcome==CommitResult.Rejected,"Invalid checkpoint rejected");
        Check(!AsaasProductionRuntimePolicy.Avaliar(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()).PodeOperar,"Runtime gate remains closed");
    }
}
