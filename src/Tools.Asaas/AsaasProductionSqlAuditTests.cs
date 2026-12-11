using Microsoft.Data.SqlClient;

internal static class AsaasProductionSqlAuditTests
{
    internal static bool Run()
    {
        var values = new Dictionary<string,string> {
            ["Asaas__Environment"] = "Production",
            ["Asaas__Enabled"] = "false",
            ["Asaas__DatabaseIdentity"] = Guid.NewGuid().ToString(),
            ["Asaas__Production__AccountIdentity"] = Guid.NewGuid().ToString(),
            ["ConnectionStrings__DefaultConnection"] = "Server=offline.invalid;Database=PVHSAUDE;Integrated Security=true"
        };
        foreach (var f in AsaasProductionDiagnostics.Flags) values["Asaas__"+f]="false";
        bool all = true;
        void Check(string label, bool expected)
        {
            var ok = AsaasProductionSqlAudit.TryConfiguration(k => values.GetValueOrDefault(k), out var db, out var account, out var cs);
            bool pass = ok == expected;
            if (ok) {
                var b = new SqlConnectionStringBuilder(cs);
                pass &= b.ApplicationIntent == ApplicationIntent.ReadOnly && !b.Pooling && b.ConnectTimeout == 5 &&
                    db == Guid.Parse(values["Asaas__DatabaseIdentity"]) && account == Guid.Parse(values["Asaas__Production__AccountIdentity"]);
            }
            all &= pass;
            Console.WriteLine((pass ? "PASS: " : "FAIL: ") + label);
        }
        void Reject(string key, string value)
        {
            var previous = values[key];
            values[key] = value;
            Check(key + " invalid", false);
            values[key] = previous;
        }
        Check("valid configuration; no SQL connection", true);
        Reject("Asaas__Environment","Sandbox");
        Reject("Asaas__Enabled","true");
        foreach(var f in AsaasProductionDiagnostics.Flags) Reject("Asaas__"+f,"true");
        Reject("Asaas__DatabaseIdentity",Guid.Empty.ToString());
        Reject("Asaas__Production__AccountIdentity","invalid");
        Reject("Asaas__Production__AccountIdentity",values["Asaas__DatabaseIdentity"]);
        Reject("ConnectionStrings__DefaultConnection","Server=offline.invalid;Database=master");
        Reject("ConnectionStrings__DefaultConnection","Server=offline.invalid;Database=PVHSAUDE;AttachDbFilename=test.mdf");
        Reject("ConnectionStrings__DefaultConnection","invalid");
        Reject("ConnectionStrings__DefaultConnection","");
        return all;
    }
}
