using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;

internal static class AsaasProductionSqlScopeTests
{
    private const string Server = "sql.fixture.invalid,1433";
    private const string Database = "PVHSAUDE_Production_Declarado";
    private const string Valid = "Server="+Server+";Database="+Database+
        ";User ID=fixture-app;Password='FICTICIO;nao-segredo';Encrypt=True;TrustServerCertificate=False";
    private const string Integrated = "Server="+Server+";Database="+Database+
        ";Integrated Security=true;Encrypt=Mandatory;TrustServerCertificate=False";

    internal static void Run()
    {
        int passed=0, count=0;
        void Check(string label,bool result)
        {
            count++;if(result)passed++;
            Console.WriteLine((result?"PASS: ":"FAIL: ")+label);
        }
        var scope=typeof(AsaasProductionOperationalPreflight).Assembly.GetType("PVHSAUDE.Api.Services.AsaasProductionRuntimeScope");
        var method=scope?.GetMethod("AlvoOperacionalValido",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static,
            binder:null,types:[typeof(string),typeof(string),typeof(string),typeof(string)],modifiers:null);
        Check("pure internal runtime validation method exists and returns boolean",method?.ReturnType==typeof(bool));
        if(method is null||method.ReturnType!=typeof(bool))
            throw new InvalidOperationException("Runtime SQL strict validation method absent (RED).");
        bool ValidTarget(string? raw,string? effective,string? server=Server,string? database=Database)=>
            method.Invoke(null,[raw,effective,server,database]) is true;
        bool RejectBoth(string value)=>!ValidTarget(value,value)&&!ValidTarget(Valid,value)&&!ValidTarget(value,Valid);
        Check("valid explicit encrypted SQL authentication",ValidTarget(Valid,Valid));
        Check("integrated authentication with no credentials",ValidTarget(Integrated,Integrated));
        Check("same canonical values in different order and aliases",ValidTarget(Valid,
            "TrustServerCertificate=False;Encrypt=Mandatory;Password='FICTICIO;nao-segredo';UID=fixture-app;Initial Catalog="+Database+";Data Source="+Server));
        Check("equivalent explicit Strict",ValidTarget(Valid.Replace("Encrypt=True","Encrypt=Strict"),Valid.Replace("Encrypt=True","Encrypt=Strict")));
        Check("no raw declaration",!ValidTarget(null,Valid));
        Check("empty effective declaration",!ValidTarget(Valid,""));
        Check("missing declared server",!ValidTarget(Valid,Valid,null));
        Check("missing declared database",!ValidTarget(Valid,Valid,Server,null));
        Check("different configured host",!ValidTarget(Valid,Valid,"other.fixture.invalid,1433"));
        Check("different configured database",!ValidTarget(Valid,Valid,Server,"Other"));
        Check("host casing mismatch",RejectBoth(Valid.Replace(Server,Server.ToUpperInvariant())));
        Check("host port mismatch",RejectBoth(Valid.Replace(Server,"sql.fixture.invalid")));
        Check("catalog casing mismatch",RejectBoth(Valid.Replace(Database,Database.ToUpperInvariant())));
        Check("LocalDB not operational",!ValidTarget(Valid.Replace(Server,@"(localdb)\MSSQLLocalDB"),Valid.Replace(Server,@"(localdb)\MSSQLLocalDB"),@"(localdb)\MSSQLLocalDB",Database));
        Check("homologation not operational",!ValidTarget(Valid.Replace(Database,"PVHSAUDE_HOMOLOGACAO"),Valid.Replace(Database,"PVHSAUDE_HOMOLOGACAO"),Server,"PVHSAUDE_HOMOLOGACAO"));
        Check("fixture database not operational",!ValidTarget(Valid.Replace(Database,"PVHSAUDE_AsaasProductionTeste_abc"),Valid.Replace(Database,"PVHSAUDE_AsaasProductionTeste_abc"),Server,"PVHSAUDE_AsaasProductionTeste_abc"));
        foreach(var (label,value) in new (string,string)[]{
            ("missing explicit Encrypt",Valid.Replace(";Encrypt=True","")),
            ("missing explicit certificate trust",Valid.Replace(";TrustServerCertificate=False","")),
            ("optional encryption",Valid.Replace("Encrypt=True","Encrypt=Optional")),
            ("trust bypass",Valid.Replace("TrustServerCertificate=False","TrustServerCertificate=True")),
            ("strict with trust bypass",Valid.Replace("Encrypt=True","Encrypt=Strict").Replace("TrustServerCertificate=False","TrustServerCertificate=True")),
            ("duplicate server alias",Valid+";Data Source="+Server),
            ("duplicate catalog alias",Valid+";Initial Catalog="+Database),
            ("duplicate certificate trust alias",Valid+";trustservercertificate=false"),
            ("duplicate Encrypt key",Valid+";Encrypt=True"),
            ("duplicate user alias",Valid+";UID=fixture-app"),
            ("attach file",Valid+";AttachDbFilename=fixture.mdf"),
            ("empty attach override",Valid+";AttachDbFilename=''"),
            ("failover partner",Valid+";Failover Partner=other.invalid"),
            ("hostname certificate override",Valid+";Host Name In Certificate="+Server),
            ("server certificate override",Valid+";Server Certificate=fixture.cer"),
            ("network override",Valid+";Network Library=dbmssocn"),
            ("server SPN override",Valid+";Server SPN=fixture"),
            ("explicit user instance override",Valid+";User Instance=false"),
            ("administrator identity",Valid.Replace("fixture-app","sa")),
            ("administrator casing",Valid.Replace("fixture-app","SA")),
            ("administrator whitespace",Valid.Replace("fixture-app","' sa '")),
            ("blank SQL password",Valid.Replace("'FICTICIO;nao-segredo'","''")),
            ("integrated identity plus SQL credentials",Valid+";Integrated Security=true"),
            ("unsupported auth mode",Valid+";Authentication=Active Directory Integrated"),
            ("persist security info true",Valid+";Persist Security Info=true"),
            ("read only intent not runtime",Valid+";ApplicationIntent=ReadOnly"),
            ("invalid declaration","invalid"),
            ("control character in declaration",Valid+"\n"),
            ("oversize declaration",Valid+";Application Name="+new string('a',8200))
        })
            Check(label,RejectBoth(value));

        Check("effective credentials changed",!ValidTarget(Valid,Valid.Replace("FICTICIO;nao-segredo","FICTICIO;different")));
        Check("effective principal changed",!ValidTarget(Valid,Valid.Replace("fixture-app","other-app")));
        Check("effective auth mode changed",!ValidTarget(Valid,Integrated));
        Check("effective nonsecret setting changed",!ValidTarget(Valid,Valid+";Pooling=false"));
        Check("effective explicit encryption mode changed",!ValidTarget(Valid,Valid.Replace("Encrypt=True","Encrypt=Strict")));
        Check("raw hostile duplicate cannot be erased by context normalization",!ValidTarget(Valid+";Server="+Server,Valid));

        foreach(var suffix in new[]{";Host Name In Certificate=other.invalid",";Server Certificate=fixture.cer",
            ";Failover Partner=other.invalid",";AttachDbFilename=''",";User Instance=false",";Persist Security Info=True"})
        {
            var values=AsaasProductionOperationalPreflightTests.Values();
            values["ConnectionStrings:DefaultConnection"]+=suffix;
            var report=AsaasProductionOperationalPreflight.Avaliar(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
            Check("preflight refuses operational override without authority",!report.ConfiguracaoPreparada&&!report.PodeOperar);
        }
        var ready=AsaasProductionOperationalPreflight.Avaliar(new ConfigurationBuilder()
            .AddInMemoryCollection(AsaasProductionOperationalPreflightTests.Values()).Build());
        Check("valid preflight remains NO-GO",ready.ConfiguracaoPreparada&&!ready.PodeOperar);
        Check("hard gate remains false",!AsaasProductionRuntimePolicy.Avaliar(new ConfigurationBuilder()
            .AddInMemoryCollection(AsaasProductionOperationalPreflightTests.Values()).Build()).PodeOperar);
        Console.WriteLine((passed==count?"PASS: ":"FAIL: ")+$"{passed}/{count} pure runtime SQL scope checks; no SQL or network.");
        if(passed!=count)throw new InvalidOperationException("Runtime SQL scope tests failed.");
    }
}
