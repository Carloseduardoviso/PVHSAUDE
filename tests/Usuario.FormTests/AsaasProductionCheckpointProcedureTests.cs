using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Infra.Data.Config;
using PVHSAUDE.Api.Services;
using static PVHSAUDE.Api.Services.AsaasProductionControlCandidate;

internal static class AsaasProductionCheckpointProcedureTests
{
    public static void Run()
    {
        static void Check(bool pass,string label)
        {
            if(!pass) throw new Exception("FAIL: "+label);
            Console.WriteLine("PASS: "+label);
        }
        var name=AsaasProductionCheckpointSqlEnsaioStore.Prefix+Guid.NewGuid().ToString("N");
        var db=Guid.NewGuid(); var account=Guid.NewGuid();
        var p=new Checkpoint(Guid.NewGuid(),new string('A',64),1,new string('B',64),false);
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Asaas:Production:RuntimeEnabled"]="true",["ConnectionStrings:DefaultConnection"]="Server=unreachable.invalid;Database=PVHSAUDE"
        }).Build();
        Check(new AsaasProductionCheckpointProcedureCandidate(config).Commit(p)==CommitResult.Unavailable,"Operational gate denies before connection");
        try { _=AsaasProductionCheckpointProcedureCandidate.ForEnsaio("PVHSAUDE",db,account); throw new Exception("FAIL: fixture guard"); }
        catch(ArgumentException){Console.WriteLine("PASS: Operational catalog cannot use fixture");}
        using var master=new SqlConnection(@"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True;Pooling=False;Connect Timeout=20");
        master.Open();
        static void Sql(SqlConnection c,string sql)
        {
            using var cmd=c.CreateCommand(); cmd.CommandText=sql; cmd.CommandTimeout=30; cmd.ExecuteNonQuery();
        }
        static int Count(SqlConnection c)
        {
            using var cmd=c.CreateCommand(); cmd.CommandText="SELECT COUNT(*) FROM dbo.AsaasProductionCheckpointHistory"; return (int)cmd.ExecuteScalar()!;
        }
        static void Reject(SqlConnection c,string sql,int error,string label)
        {
            try{Sql(c,sql);}catch(SqlException e) when(e.Number==error){Console.WriteLine("PASS: "+label);return;}
            throw new Exception("FAIL: "+label);
        }
        bool created=false;
        try
        {
            Sql(master,$"CREATE DATABASE [{name}]"); created=true;
            Sql(master,$"ALTER DATABASE [{name}] SET DELAYED_DURABILITY=DISABLED");
            var cs=new SqlConnectionStringBuilder(master.ConnectionString){InitialCatalog=name};
            using var conn=new SqlConnection(cs.ConnectionString); conn.Open();
            Sql(conn,"CREATE TABLE dbo.AsaasAmbienteBanco(Id int PRIMARY KEY, AmbienteAsaas nvarchar(16), DatabaseIdentity uniqueidentifier, ContaAsaasIdentidade uniqueidentifier)");
            Sql(conn,AsaasProductionCheckpointSchemaCandidate.CreateTable);
            Sql(conn,AsaasProductionCheckpointSchemaCandidate.ProtectHistory);
            Sql(conn,AsaasProductionCheckpointSchemaCandidate.CreateProcedure);
            Check(Count(conn)==0,"DDL creates empty history");
            Sql(conn,AsaasProductionCheckpointSchemaCandidate.Down);
            Sql(conn,AsaasProductionCheckpointSchemaCandidate.CreateTable);
            Sql(conn,AsaasProductionCheckpointSchemaCandidate.ProtectHistory);
            Sql(conn,AsaasProductionCheckpointSchemaCandidate.CreateProcedure);
            Check(Count(conn)==0,"Empty DDL rollback and reapply succeeds");
            AsaasProductionCheckpointProcedureCandidate Store()=>AsaasProductionCheckpointProcedureCandidate.ForEnsaio(name,db,account);
            Check(Store().Commit(p)==CommitResult.Unavailable,"No marker denied");
            using(var marker=conn.CreateCommand())
            {
                marker.CommandText="INSERT dbo.AsaasAmbienteBanco VALUES(1,'Production',@db,@account)";
                marker.Parameters.AddWithValue("@db",db);marker.Parameters.AddWithValue("@account",account);marker.ExecuteNonQuery();
            }
            Check(AsaasProductionCheckpointProcedureCandidate.ForEnsaio(name,db,Guid.NewGuid()).Commit(p)==CommitResult.Unavailable,"Wrong account denied");
            int Direct(string grant,string data)
            {
                using var cmd=conn.CreateCommand();
                cmd.CommandText="DECLARE @r int; EXEC @r=dbo.AsaasProductionCheckpointCommit @approval,@db,@account,@grant,1,@payload,0; SELECT @r;";
                cmd.Parameters.AddWithValue("@approval",Guid.NewGuid());
                cmd.Parameters.AddWithValue("@db",db); cmd.Parameters.AddWithValue("@account",account);
                cmd.Parameters.AddWithValue("@grant",grant); cmd.Parameters.AddWithValue("@payload",data);
                return (int)cmd.ExecuteScalar()!;
            }
            Check(Direct(p.GrantSha256+"A",p.PayloadSha256)==1,"Oversize SQL grant hash denied without truncation");
            Check(Direct(p.GrantSha256+" ",p.PayloadSha256)==1,"Trailing hash whitespace denied");
            Check(Direct(p.GrantSha256,new string('0',64))==1,"Zero SQL payload hash denied");
            Sql(master,$"ALTER DATABASE [{name}] SET DELAYED_DURABILITY=FORCED");
            Check(Store().Commit(p)==CommitResult.Unavailable,"Forced delayed durability denied");
            Sql(master,$"ALTER DATABASE [{name}] SET DELAYED_DURABILITY=DISABLED");
            Check(Store().Commit(p)==CommitResult.Committed&&Count(conn)==1,"First durable append");
            Check(Store().Commit(p)==CommitResult.Committed&&Count(conn)==1,"Exact replay no duplicate");
            Check(Store().Commit(p with{PayloadSha256=new string('C',64)})==CommitResult.Rejected,"Conflicting replay rejected");
            var stop=p with{Sequence=2,TerminalStop=true};
            Check(Store().Commit(stop)==CommitResult.Committed&&Count(conn)==2,"Terminal state appended");
            Check(Store().Commit(p)==CommitResult.Rejected,"Old sequence denied");
            Check(Store().Commit(p with{Sequence=3})==CommitResult.Rejected,"Stopped approval cannot resume");
            Check(Store().Commit(stop with{Sequence=3,GrantSha256=new string('D',64)})==CommitResult.Rejected,"Grant cannot change");
            Reject(conn,"UPDATE dbo.AsaasProductionCheckpointHistory SET TerminalStop=0",51141,"Direct update denied");
            Reject(conn,"DELETE dbo.AsaasProductionCheckpointHistory",51141,"Direct delete denied");
            Reject(conn,AsaasProductionCheckpointSchemaCandidate.Down,51142,"Rollback refuses evidence loss");
            Check(Count(conn)==2,"Rollback preserved every row");
            var q=p with{ApprovalId=Guid.NewGuid()};
            var t1=Task.Run(()=>Store().Commit(q)); var t2=Task.Run(()=>Store().Commit(q with{PayloadSha256=new string('E',64)}));
            Task.WaitAll(t1,t2);
            Check(new[]{t1.Result,t2.Result}.Count(x=>x==CommitResult.Committed)==1 &&
                new[]{t1.Result,t2.Result}.Count(x=>x==CommitResult.Rejected)==1 && Count(conn)==3,"Concurrent conflict one durable winner");
            Sql(conn,"CREATE USER CheckpointFixtureUser WITHOUT LOGIN; GRANT EXECUTE ON dbo.AsaasProductionCheckpointCommit TO CheckpointFixtureUser");
            Sql(conn,"EXECUTE AS USER='CheckpointFixtureUser'");
            try
            {
                Reject(conn,"SELECT * FROM dbo.AsaasProductionCheckpointHistory",229,"Execute-only identity cannot read history directly");
                Reject(conn,"DELETE dbo.AsaasProductionCheckpointHistory",229,"Execute-only identity cannot delete history");
                using var cmd=conn.CreateCommand(); cmd.CommandText="DECLARE @r int; EXEC @r=dbo.AsaasProductionCheckpointCommit @approval,@db,@account,@grant,1,@payload,0; SELECT @r;";
                cmd.Parameters.AddWithValue("@approval",Guid.NewGuid());cmd.Parameters.AddWithValue("@db",db);cmd.Parameters.AddWithValue("@account",account);
                cmd.Parameters.AddWithValue("@grant",p.GrantSha256);cmd.Parameters.AddWithValue("@payload",p.PayloadSha256);
                Check((int)cmd.ExecuteScalar()! == 0,"Execute-only identity can call checkpoint procedure");
            }
            finally{Sql(conn,"REVERT");}
            Sql(conn,"UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Sandbox'");
            Check(Store().Commit(p with{ApprovalId=Guid.NewGuid()})==CommitResult.Unavailable,"Sandbox marker denied");
        }
        finally
        {
            if(created){Sql(master,$"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE");Sql(master,$"DROP DATABASE [{name}]");Console.WriteLine("FIXTURE_DELETED");}
        }
    }
}
