using Microsoft.Data.SqlClient;

internal static class AsaasProductionSqlAuditTests
{
    internal static bool Run()
    {
        const string strictConnection = "Server=offline.invalid;Database=PVHSAUDE;Integrated Security=true;Encrypt=True;TrustServerCertificate=False";
        var values = new Dictionary<string,string> {
            ["Asaas__Environment"] = "Production",
            ["Asaas__Enabled"] = "false",
            ["Asaas__DatabaseIdentity"] = Guid.NewGuid().ToString("D"),
            ["Asaas__Production__AccountIdentity"] = Guid.NewGuid().ToString("D"),
            ["Asaas__Production__DatabaseServer"] = "offline.invalid",
            ["Asaas__Production__DatabaseName"] = "PVHSAUDE",
            ["ConnectionStrings__DefaultConnection"] = strictConnection
        };
        foreach (var f in AsaasProductionDiagnostics.Flags) values["Asaas__"+f]="false";
        bool all = true; int count = 0, passed = 0;
        void Check(string label, bool expected)
        {
            var ok = AsaasProductionSqlAudit.TryConfiguration(k => values.GetValueOrDefault(k), out var db, out var account, out var cs);
            bool pass = ok == expected;
            if (ok) {
                var b = new SqlConnectionStringBuilder(cs);
                pass &= b.ApplicationIntent == ApplicationIntent.ReadOnly && !b.Pooling && b.ConnectTimeout == 5 &&
                    b.DataSource == values.GetValueOrDefault("Asaas__Production__DatabaseServer") &&
                    b.InitialCatalog == values.GetValueOrDefault("Asaas__Production__DatabaseName") &&
                    b.ShouldSerialize("Encrypt") && b.ShouldSerialize("TrustServerCertificate") &&
                    !b.TrustServerCertificate &&
                    (b.Encrypt.Equals(SqlConnectionEncryptOption.Mandatory)||b.Encrypt.Equals(SqlConnectionEncryptOption.Strict)) &&
                    Guid.TryParse(values.GetValueOrDefault("Asaas__DatabaseIdentity"), out var expectedDb) && db==expectedDb &&
                    Guid.TryParse(values.GetValueOrDefault("Asaas__Production__AccountIdentity"),out var expectedAccount) && account==expectedAccount;
            } else {
                pass &= db == Guid.Empty && account == Guid.Empty && cs.Length == 0;
            }
            all &= pass; count++; if(pass)passed++;
            Console.WriteLine((pass ? "PASS: " : "FAIL: ") + label);
        }
        void Modify(string label, string key, string? value, bool expected=false)
        {
            bool existed = values.TryGetValue(key,out var previous);
            if(value is null) values.Remove(key); else values[key]=value;
            Check(label,expected);
            if(existed)values[key]=previous!;else values.Remove(key);
        }
        void Connection(string label,string value,bool expected=false)=>Modify(label,"ConnectionStrings__DefaultConnection",value,expected);
        Check("valid explicit Mandatory configuration; no SQL connection", true);
        Connection("Mandatory explicit",strictConnection.Replace("Encrypt=True","Encrypt=Mandatory"),true);
        Connection("Strict explicit",strictConnection.Replace("Encrypt=True","Encrypt=Strict"),true);
        Connection("quoted synthetic credential separator", "Server=offline.invalid;Database=PVHSAUDE;User ID=ficticio;Password='fixture;not-real';Encrypt=True;TrustServerCertificate=False",true);
        Connection("aliases accepted when single canonical key", "Data Source=offline.invalid;Initial Catalog=PVHSAUDE;Integrated Security=true;Encrypt=True;TrustServerCertificate=False",true);
        Modify("declared environment not Production","Asaas__Environment","Sandbox");
        Modify("legacy enabled","Asaas__Enabled","true");
        foreach(var f in AsaasProductionDiagnostics.Flags) Modify("sandbox flag enabled "+f,"Asaas__"+f,"true");
        Modify("database identity empty","Asaas__DatabaseIdentity",Guid.Empty.ToString());
        Modify("account identity malformed","Asaas__Production__AccountIdentity","invalid");
        Modify("shared identity","Asaas__Production__AccountIdentity",values["Asaas__DatabaseIdentity"]);
        Modify("declared SQL server absent","Asaas__Production__DatabaseServer",null);
        Modify("declared SQL server mismatched","Asaas__Production__DatabaseServer","other.invalid");
        Modify("declared SQL server whitespace","Asaas__Production__DatabaseServer"," offline.invalid");
        Modify("declared SQL database absent","Asaas__Production__DatabaseName",null);
        Modify("declared SQL database mismatched","Asaas__Production__DatabaseName","PVHSAUDE_Homolog");
        Connection("catalog master denied",strictConnection.Replace("Database=PVHSAUDE","Database=master"));
        Connection("server mismatch",strictConnection.Replace("Server=offline.invalid","Server=other.invalid"));
        Connection("server casing alias",strictConnection.Replace("Server=offline.invalid","Server=OFFLINE.INVALID"));
        Connection("server port mismatch",strictConnection.Replace("Server=offline.invalid","Server=offline.invalid,1433"));
        Connection("attachment denied",strictConnection+";AttachDbFilename=test.mdf");
        Connection("empty attachment override denied",strictConnection+";AttachDbFilename=''");
        Connection("missing Encrypt denied",strictConnection.Replace(";Encrypt=True",""));
        Connection("missing TrustServerCertificate denied",strictConnection.Replace(";TrustServerCertificate=False",""));
        Connection("Optional encryption denied",strictConnection.Replace("Encrypt=True","Encrypt=Optional"));
        Connection("Encrypt false denied",strictConnection.Replace("Encrypt=True","Encrypt=False"));
        Connection("trust bypass denied",strictConnection.Replace("TrustServerCertificate=False","TrustServerCertificate=True"));
        Connection("Strict with explicit trust bypass still denied",strictConnection.Replace("Encrypt=True","Encrypt=Strict").Replace("TrustServerCertificate=False","TrustServerCertificate=True"));
        Connection("duplicate Encrypt key denied",strictConnection+";Encrypt=True");
        Connection("duplicate Trust key case alias denied",strictConnection+";trustservercertificate=False");
        Connection("duplicate Server alias denied",strictConnection+";Data Source=offline.invalid");
        Connection("duplicate Database alias denied",strictConnection+";Initial Catalog=PVHSAUDE");
        Connection("failover override denied",strictConnection+";Failover Partner=other.invalid");
        Connection("hostname certificate override denied",strictConnection+";Host Name In Certificate=offline.invalid");
        Connection("server certificate pin override denied",strictConnection+";Server Certificate=fixture.cer");
        Connection("administrator denied","Server=offline.invalid;Database=PVHSAUDE;User ID=sa;Password=ficticio;Encrypt=True;TrustServerCertificate=False");
        Connection("administrator case alias denied","Server=offline.invalid;Database=PVHSAUDE;User ID=SA;Password=ficticio;Encrypt=True;TrustServerCertificate=False");
        Connection("blank SQL password denied","Server=offline.invalid;Database=PVHSAUDE;User ID=fixture-app;Password='';Encrypt=True;TrustServerCertificate=False");
        Connection("integrated security mixed with password denied",strictConnection+";User ID=fixture-app;Password=ficticio");
        Connection("persist secret denied",strictConnection+";Persist Security Info=True");
        Connection("malformed connection","invalid");
        Connection("empty connection","");
        Connection("control character denied",strictConnection+"\n");
        Connection("oversized connection",strictConnection+";Application Name="+new string('a',8192));
        Console.WriteLine((all ? "PASS: " : "FAIL: ") + $"{passed}/{count} SQL audit declaration checks; no database connections.");
        return all;
    }
}
