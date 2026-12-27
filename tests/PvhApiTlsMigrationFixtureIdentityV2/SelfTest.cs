using System.Data.Common;
using System.Text;
using Microsoft.Data.SqlClient;

namespace PvhApiTlsMigrationFixture;

internal static class SelfTest
{
    private const string Run="1234567890abcdef1234567890abcdef";
    private const string Source="abcdef1234567890abcdef1234567890";
    private static readonly string Password="Pvh!9a"+new string('A',48);
    private static string Json(string run=Run,string source=Source,string sql="172.18.0.2",string client="172.18.0.3",string? password=null)
        => "{\"run\":\""+run+"\",\"sourceId\":\""+source+"\",\"sqlIp\":\""+sql+"\",\"clientIp\":\""+client+"\",\"password\":\""+(password??Password)+"\"}";
    internal static int Execute()
    {
        int count=0;
        void Check(bool valid) { if(!valid) throw new FixtureFault("PURE_CHECK"); count++; }
        void Reject(Action action)
        {
            bool denied=false;
            try { action(); } catch (FixtureFault) { denied=true; }
            Check(denied);
        }
        FixtureInput Parse(string json)=>FixtureInput.Parse(Encoding.UTF8.GetBytes(json));
        try
        {
            var input=Parse(Json());
            Check(input.Run==Run && input.SourceId==Source && input.Endpoint==Run+".fixture.invalid");
            Check(input.Database=="PVHBackupSrc_"+Source && input.Login=="pvh_tls_migrator_"+Run);
            Check(input.DataFile=="/var/opt/mssql/data/pvh-src-"+Source+".mdf" && input.LogFile.EndsWith(Source+".ldf",StringComparison.Ordinal));
            var c=input.Connection();
            Check(c.DataSource=="tcp:"+Run+".fixture.invalid,1433" && c.InitialCatalog==input.Database && c.UserID==input.Login);
            Check(c.Encrypt==SqlConnectionEncryptOption.Mandatory && !c.TrustServerCertificate && !c.Pooling && c.ConnectRetryCount==0);
            Check(c.Authentication==SqlAuthenticationMethod.SqlPassword && !c.IntegratedSecurity && !c.Enlist && !c.MultipleActiveResultSets && !c.PersistSecurityInfo);
            Check(c.Password==Password && c.ApplicationIntent==ApplicationIntent.ReadWrite && !input.ToString().Contains(Password,StringComparison.Ordinal));
            foreach(var invalid in new[]{
                "", "[]", "{}", Json()[..^1]+",\"run\":\""+Run+"\"}", Json()[..^1]+",\"targetMigration\":\"latest\"}",
                Json()[..^1]+",\"host\":\"production\"}", Json()[..^1]+",\"database\":\"master\"}",
                Json()[..^1]+",\"connectionString\":\"Server=prod\"}", Json().Replace("\"run\"","\"Run\"",StringComparison.Ordinal),
                Json().Replace("\"sqlIp\":\"172.18.0.2\",","",StringComparison.Ordinal), Json()+",",
                Json(run:new string('0',32)), Json(source:new string('0',32)), Json(source:Run),
                Json(run:Run.ToUpperInvariant()), Json(source:Source.ToUpperInvariant()), Json(run:Run+";DROP"),
                Json(sql:"8.8.8.8"), Json(sql:"127.0.0.1"), Json(sql:"172.32.0.2"), Json(sql:"172.018.0.2"),
                Json(sql:"172.18.0.256"), Json(sql:"::1"), Json(sql:"172.18.0.3"), Json(client:"169.254.1.1"),
                Json(password:"secret"), Json(password:"Pvh!9a"+new string('a',48)), Json(password:Password+" "),
                Json(password:"Pvh!9a"+new string('A',47)), Json(password:"Pvh!9a"+new string('A',49)), new string('x',4097)
            }) Reject(()=>Parse(invalid));
            Check(FixtureInput.PrivateIp("10.1.2.3") && FixtureInput.PrivateIp("192.168.1.2") && FixtureInput.PrivateIp("172.31.255.254"));
            MigrationCatalog.AssertCatalog(MigrationCatalog.Ordered.ToArray()); Check(true);
            Check(MigrationCatalog.Hash(MigrationCatalog.Ordered)==MigrationCatalog.AllHash);
            Check(MigrationCatalog.Hash(MigrationCatalog.Ordered.Take(60))==MigrationCatalog.PrefixHash);
            Reject(()=>MigrationCatalog.AssertCatalog(MigrationCatalog.Ordered.Take(60).ToArray()));
            Reject(()=>MigrationCatalog.AssertCatalog(MigrationCatalog.Ordered.Take(61).ToArray()));
            MigrationCatalog.AssertPending(MigrationCatalog.Ordered.Skip(60).ToArray()); Check(true);
            Reject(()=>MigrationCatalog.AssertPending(MigrationCatalog.Ordered.Skip(60).Take(1).ToArray()));
            Reject(()=>MigrationCatalog.AssertPending(MigrationCatalog.Ordered.Skip(60).Reverse().ToArray()));
            Reject(()=>MigrationCatalog.AssertCatalog(MigrationCatalog.Ordered.Reverse().ToArray()));
            Reject(()=>MigrationCatalog.AssertCatalog(MigrationCatalog.Ordered.Concat(new[]{"unknown"}).ToArray()));
            var duplicate=MigrationCatalog.Ordered.ToArray();duplicate[2]=duplicate[1];Reject(()=>MigrationCatalog.AssertCatalog(duplicate));
            var missing=MigrationCatalog.Ordered.ToArray();missing[59]="20261226233733_AsaasProductionPersistenciaSegregada";Reject(()=>MigrationCatalog.AssertCatalog(missing));
            foreach(int n in new[]{0,1,2,3,16,25,26,57,60}) { MigrationCatalog.AssertApplied(MigrationCatalog.Ordered.Take(n).ToArray(),n);Check(true); }
            Reject(()=>MigrationCatalog.AssertApplied(MigrationCatalog.Ordered.ToArray(),61));
            Reject(()=>MigrationCatalog.AssertApplied([], -1));
            Reject(()=>MigrationCatalog.AssertApplied(MigrationCatalog.Ordered.Take(1).ToArray(),2));
            Reject(()=>MigrationCatalog.AssertApplied(MigrationCatalog.Ordered.Skip(1).Take(2).ToArray(),2));
            Reject(()=>MigrationCatalog.AssertApplied(MigrationCatalog.Ordered.Take(3).Reverse().ToArray(),3));
            var d=SqlDiagnostics.Classify(new[]{207});Check(d.Category=="SQL_SCHEMA_OBJECT" && d.Numbers.SequenceEqual(new[]{207}) && !d.Unknown);
            d=SqlDiagnostics.Classify(new[]{1750,207,1750});Check(d.Category=="SQL_MULTIPLE_KNOWN" && d.Numbers.SequenceEqual(new[]{207,1750}) && !d.Unknown);
            d=SqlDiagnostics.Classify(new[]{99999,207});Check(d.Category=="SQL_OTHER" && d.Numbers.SequenceEqual(new[]{207}) && d.Unknown);
            d=SqlDiagnostics.Classify(new[]{99999});Check(d.Category=="SQL_OTHER" && d.Numbers.Length==0 && d.Unknown);
            d=SqlDiagnostics.Classify(Enumerable.Repeat(207,17));Check(d.Category=="SQL_ERROR_LIMIT" && d.Numbers.Length==0);
            d=SqlDiagnostics.Classify(new[]{102,207,208,1750,1934});Check(d.Category=="SQL_ERROR_LIMIT" && d.Numbers.Length==0);
            d=SqlDiagnostics.Classify(Array.Empty<int>());Check(d.Category=="SQL_FAILURE_OTHER" && d.Unknown);
            foreach(var sql in new[]{"ALTER TABLE [A] ADD [B] int NULL;","CREATE UNIQUE INDEX IX ON dbo.A(B) WHERE B IS NOT NULL;","UPDATE [A] SET B=1;","EXEC sp_rename N'A.B',N'C','COLUMN';","SELECT 1","EXEC sp_getapplock"}) Check(!ExactCommandFence.Forbidden(sql));
            foreach(var sql in new[]{"CREATE DATABASE [x];","DROP DATABASE [x];","ALTER DATABASE [x] SET OFFLINE;","USE [master];","CREATE LOGIN L WITH PASSWORD='x';","DROP LOGIN L;","BACKUP DATABASE X TO DISK='x';","RESTORE LOG X FROM DISK='x';","SELECT * FROM OPENROWSET(...)","EXEC sp_addlinkedserver","SELECT * FROM OPENQUERY(...)","EXEC(N'CREATE DATABASE [x]')"}) Check(ExactCommandFence.Forbidden(sql));
            Reject(()=>new NoEfReopen().ConnectionOpening(null!,null!,default));

            System.Data.DataTable MakeIdentityTable(int wrongType=-1,int nullOrdinal=-1)
            {
                var table=new System.Data.DataTable();
                object[] values=new object[35];
                for(int i=0;i<35;i++)
                {
                    var type=Identity.ExpectedType(i);
                    if (i==wrongType) type=type==typeof(int)?typeof(short):typeof(int);
                    table.Columns.Add("C"+i,type);
                    values[i]=i==nullOrdinal?DBNull.Value:type==typeof(string)?"synthetic":type==typeof(short)?(object)(short)1:1;
                }
                table.Rows.Add(values);
                return table;
            }
            void DenyCode(Action action,string code)
            {
                try { action(); }
                catch(FixtureFault f) { Check(f.Code==code);return; }
                Check(false);
            }
            using(var r=MakeIdentityTable().CreateDataReader())
            {
                Check(r.Read()); Identity.ValidateColumns(r);Check(true);
                Check(Identity.ReadValue(r,1,r.GetInt32)==1);
                Check(Identity.ReadValue(r,0,r.GetString)=="synthetic");
                DenyCode(()=>Identity.ReadValue(r,1,r.GetString),"SQL_IDENTITY_TYPE_01");
                DenyCode(()=>Identity.ReadValue<int>(r,1,_=>throw new InvalidCastException("not disclosed")),"SQL_IDENTITY_VALUE_01");
            }
            for(int i=0;i<35;i++)
            {
                using var wrong=MakeIdentityTable(wrongType:i).CreateDataReader();
                Check(wrong.Read());
                DenyCode(()=>Identity.ValidateColumns(wrong),Identity.ColumnCode("TYPE",i));
                using var nil=MakeIdentityTable(nullOrdinal:i).CreateDataReader();
                Check(nil.Read());
                DenyCode(()=>Identity.ValidateColumns(nil),Identity.ColumnCode("NULL",i));
            }
            using(var r=new System.Data.DataTable().CreateDataReader())
                DenyCode(()=>Identity.ValidateColumns(r),"SQL_IDENTITY_SHAPE");
            DenyCode(()=>Identity.ColumnCode("TYPE",35),"SQL_IDENTITY_SHAPE");
            DenyCode(()=>Identity.ColumnCode("RAW",0),"SQL_IDENTITY_SHAPE");
            Console.WriteLine($"PVH_EF_PURE_PASS|{count}");
            return 0;
        }
        catch { Console.WriteLine($"PVH_EF_PURE_FAIL|{count}");return 2; }
    }
}
