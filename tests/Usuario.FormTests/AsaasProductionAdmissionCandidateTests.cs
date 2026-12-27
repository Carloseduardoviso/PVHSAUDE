using System.Security.Cryptography;
using System.Text;
using PVHSAUDE.Api.Services;
using static PVHSAUDE.Api.Services.AsaasProductionAdmissionCandidate;

internal static class AsaasProductionAdmissionCandidateTests
{
    public static void Run()
    {
        void Check(bool condition,string label)
        {
            if(!condition) throw new Exception("FAIL: "+label);
            Console.WriteLine("PASS: "+label);
        }
        string Digest(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var otherKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var now=new DateTimeOffset(2026,12,27,12,0,0,TimeSpan.Zero);
        var target=new Target(Digest("synthetic release"),Guid.NewGuid(),Guid.NewGuid(),"account_fixture",Digest("synthetic schema"),Digest("synthetic config"));
        var evidence=new[]{"BACKUP_RESTORE","DATABASE_IDENTITY","MIGRATION_LEDGER","SQL_TLS","REMOTE_ACCOUNT",
            "SANDBOX_E2E","WEBHOOK","INDEPENDENT_REVIEW","ROLLBACK_PLAN","OPERATOR_APPROVAL"}
            .Select(x=>new Evidence(x,Digest("fictitious:"+x))).ToArray();
        var grant=new Grant(Guid.NewGuid(),target,now.AddMinutes(-5),now.AddMinutes(25),["Emission","Ingress"],evidence);
        byte[] Sign(Grant g)=>key.SignData(CanonicalPayload(g),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var signature=Sign(grant);
        Result EvaluateGrant(Grant? g,byte[]? sig, ECDsa? trust=null,Target? expected=null,string capability="Emission",
            DateTimeOffset? clock=null,bool? stop=false,bool? revoked=false)=>
            Evaluate(g,sig,trust??key,expected??target,capability,clock??now,stop,revoked);
        void Deny(Result result,string label)=>Check(!result.EvidenceAccepted&&!result.PodeOperar,label);
        Check(EvaluateGrant(grant,signature) is {EvidenceAccepted:true,PodeOperar:false},"Signed fixture accepted for review, runtime remains NO-GO");
        Check(EvaluateGrant(grant,signature,capability:"Ingress").EvidenceAccepted,"Exact second capability accepted");
        Deny(EvaluateGrant(grant,signature,capability:"Worker"),"Unapproved capability refused");
        Deny(EvaluateGrant(grant,signature,stop:true),"Emergency stop active");
        Deny(EvaluateGrant(grant,signature,stop:null),"Emergency stop unavailable");
        Deny(EvaluateGrant(grant,signature,revoked:true),"Revoked grant");
        Deny(EvaluateGrant(grant,signature,revoked:null),"Revocation status unavailable");
        Deny(Evaluate(grant,signature,null,target,"Emission",now,false,false),"Missing trust anchor");
        Deny(EvaluateGrant(grant,signature,otherKey),"Wrong signing key");
        Deny(EvaluateGrant(grant,signature[..63]),"Truncated signature");
        var tampered=signature.ToArray();tampered[0]^=1;
        Deny(EvaluateGrant(grant,tampered),"Tampered signature");
        Deny(EvaluateGrant(null,signature),"Missing grant");
        Deny(EvaluateGrant(grant,null),"Missing signature");
        Deny(EvaluateGrant(grant,signature,clock:grant.ExpiresUtc),"Expiry boundary rejected");
        Deny(EvaluateGrant(grant,signature,clock:grant.NotBeforeUtc.AddSeconds(-1)),"Future window rejected");
        Deny(EvaluateGrant(grant,signature,clock:now.ToOffset(TimeSpan.FromHours(-4))),"Noncanonical time rejected");
        Deny(EvaluateGrant(grant,signature,expected:target with{ReleaseSha256=Digest("other release")}),"Release mismatch");
        Deny(EvaluateGrant(grant,signature,expected:target with{DatabaseIdentity=Guid.NewGuid()}),"Database mismatch");
        Deny(EvaluateGrant(grant,signature,expected:target with{AccountIdentity=Guid.NewGuid()}),"Account mismatch");
        Deny(EvaluateGrant(grant,signature,expected:target with{RemoteAccountId="other_account"}),"Remote account mismatch");
        Deny(EvaluateGrant(grant,signature,expected:target with{SchemaSha256=Digest("new schema")}),"Schema mismatch");
        Deny(EvaluateGrant(grant,signature,expected:target with{ConfigSha256=Digest("new config")}),"Config mismatch");
        Deny(EvaluateGrant(grant with{Capabilities=["Emission","Worker"]},signature),"Tampered capability list");
        Deny(EvaluateGrant(grant with{Evidence=evidence[..9]},signature),"Missing evidence");
        Deny(EvaluateGrant(grant with{Evidence=[.. evidence[..9],evidence[0]]},signature),"Duplicate evidence type refused");
        Deny(EvaluateGrant(grant with{Evidence=[.. evidence[..9],evidence[9] with{Sha256=evidence[0].Sha256}]},signature),"Reused evidence fingerprint refused");
        Deny(EvaluateGrant(grant with{Evidence=[.. evidence[..9],evidence[9] with{Sha256=Digest("different approval")}]},signature),"Modified evidence rejected");
        Deny(EvaluateGrant(grant with{ApprovalId=Guid.NewGuid()},signature),"Approval identity bound to signature");
        Deny(EvaluateGrant(grant with{ExpiresUtc=now.AddHours(6)},signature),"Excessive validity refused");
        Deny(EvaluateGrant(grant with{Capabilities=["Emission","Emission"]},signature),"Duplicate capabilities refused");
        Deny(EvaluateGrant(grant with{Capabilities=["Emission","Unknown"]},signature),"Unknown capability refused");
        Deny(EvaluateGrant(grant with{Target=target with{RemoteAccountId="account_synthetic"}},signature,
            expected:target with{RemoteAccountId="account_synthetic"}),"Synthetic remote account cannot be operational target");
        var reordered=grant with{Capabilities=grant.Capabilities.Reverse().ToArray(),Evidence=evidence.Reverse().ToArray()};
        Check(EvaluateGrant(reordered,signature).EvidenceAccepted,"Canonical order invariant");
        Check(grant.Target==target,"No target mutation");
        Check(!AsaasProductionRuntimePolicy.Avaliar(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()).PodeOperar,
            "Existing runtime gate still closed");
    }
}
