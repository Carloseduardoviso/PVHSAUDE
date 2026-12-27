using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using System.Text.Json;

internal static class AsaasProductionOperationalPreflightTests
{
    // All configuration values here are fabricated; no configuration providers,
    // user-secrets, environment, DB connections, gateway or webhook are opened.
    private const string KeyFixture="$aact_prod_PREFLIGHT_FICTICIO_NAO_SEGREDO";
    private const string TokenFixture="PREFLIGHT_FICTICIO_TOKEN_NAO_SEGREDO_00000000";
    private const string ServerFixture="sql.fixture.invalid,1433";
    private const string DatabaseFixture="PVHSAUDE_Production_Declarado";
    private const string ConnectionFixture="Server="+ServerFixture+";Database="+DatabaseFixture+
        ";User ID=fixture-app;Password=\"FICTICIO;nao-segredo\";Encrypt=True;TrustServerCertificate=False";

    private static readonly string[] SandboxFlags=
    [
        "SandboxWritesEnabled","SandboxCheckoutEnabled","SandboxPublicCheckoutEnabled",
        "SandboxMensalidadeCheckoutEnabled","SandboxSegundaViaBeneficiarioEnabled",
        "SandboxWebhooksEnabled","SandboxFinancialPostingEnabled","SandboxWorkerEnabled","SandboxReadProbeEnabled"
    ];
    private static readonly string[] OperationalFlags=
    [
        "RuntimeEnabled","OperationalEmissionEnabled","OperationalIngressEnabled","OperationalWorkerEnabled",
        "OperationalFinancialPostingEnabled","OperationalPublicCheckoutEnabled","OperationalMensalidadeCheckoutEnabled",
        "OperationalSecondViaEnabled"
    ];
    private static readonly string[] SimulationFlags=
    [
        "RuntimeValidationEnabled","ReadOnlyProbeEnabled","EmissionSimulationEnabled","HttpContractSimulationEnabled",
        "IngressSimulationEnabled","WorkerSimulationEnabled"
    ];

    internal static Dictionary<string,string?> Values()
    {
        var data=new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Asaas:Environment"]="Production",["Asaas:Enabled"]="false",
            ["Asaas:DatabaseIdentity"]="a33738e0-1a68-46e9-ac9b-f503afb503cd",
            ["Asaas:Production:AccountIdentity"]="dfebae83-74b6-42cf-81b5-a2c23e336033",
            ["Asaas:Production:RemoteAccountId"]="account_fixture_declared",
            ["Asaas:Production:DatabaseServer"]=ServerFixture,["Asaas:Production:DatabaseName"]=DatabaseFixture,
            ["Asaas:Production:ApiKey"]=KeyFixture,["Asaas:Production:WebhookAuthToken"]=TokenFixture,
            ["ConnectionStrings:DefaultConnection"]=ConnectionFixture,
            ["Asaas:AllowAutomaticMigrations"]="false",["Database:AutoMigrateOnStartup"]="false"
        };
        foreach(var flag in SandboxFlags)data["Asaas:"+flag]="false";
        foreach(var flag in OperationalFlags.Concat(SimulationFlags))data["Asaas:Production:"+flag]="false";
        return data;
    }
    private static IConfiguration Config(Dictionary<string,string?> values)=>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    private static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception("FAIL: "+label);
        Console.WriteLine("PASS: "+label);
    }
    private static bool NoAuthority(AsaasProductionOperationalPreflight.Report report)=>
        !report.PodeOperar&&!report.IdentidadeBancoVerificada&&!report.ContaRemotaVerificada&&
        !report.WebhookHomologado&&!report.MigracaoOperacionalVerificada&&!report.HomologacaoIndependente&&
        !report.AtivacaoAutorizada;
    private static bool Redacted(AsaasProductionOperationalPreflight.Report report)
    {
        var text=JsonSerializer.Serialize(report)+report.ToString();
        return !text.Contains("FICTICIO",StringComparison.Ordinal)&&!text.Contains("fixture",StringComparison.OrdinalIgnoreCase)&&
            !text.Contains("PVHSAUDE_Production_Declarado",StringComparison.Ordinal)&&!text.Contains("PRIVATE_",StringComparison.Ordinal);
    }
    private static bool Blocked(Dictionary<string,string?> values,string reason)
    {
        var report=AsaasProductionOperationalPreflight.Avaliar(Config(values));
        return !report.ConfiguracaoPreparada&&report.Estado=="CONFIGURACAO_PENDENTE_NO_GO"&&
            report.Motivos.Contains(reason)&&NoAuthority(report)&&Redacted(report);
    }

    public static void Run()
    {
        var activation=Values();
        activation["Asaas:Production:RuntimeEnabled"]="true";
        activation["Asaas:Production:OperationalIngressEnabled"]="true";
        var candidate=AsaasProductionOperationalPreflight.AvaliarSolicitacaoAtivacao(Config(activation));
        Check(candidate.ConfiguracaoPreparada&&NoAuthority(candidate),"Ingress candidate remains NO-GO");
        activation["Asaas:Production:OperationalEmissionEnabled"]="true";
        Check(AsaasProductionOperationalPreflight.AvaliarSolicitacaoAtivacao(Config(activation)).Motivos.Contains("EMISSAO_SEM_CONCILIACAO"),"Emission requires reconciliation");
        activation["Asaas:Production:OperationalWorkerEnabled"]="true";
        activation["Asaas:Production:OperationalFinancialPostingEnabled"]="true";
        Check(AsaasProductionOperationalPreflight.AvaliarSolicitacaoAtivacao(Config(activation)).ConfiguracaoPreparada,"Coherent emission candidate");
        Check(AsaasProductionOperationalPreflight.CapacidadesSolicitadas(Config(activation))
            .SequenceEqual(new[]{"Emission","Ingress","Worker","FinancialPosting"}),"Requested capabilities match activation flags");
        activation["Asaas:Production:OperationalIngressEnabled"]="false";
        Check(!AsaasProductionOperationalPreflight.AvaliarSolicitacaoAtivacao(Config(activation)).ConfiguracaoPreparada,"Missing ingress rejected");
        var ready=AsaasProductionOperationalPreflight.Avaliar(Config(Values()));
        Check(ready.ConfiguracaoPreparada&&ready.Estado=="CONFIGURACAO_DECLARADA_PRONTA_NO_GO"&&ready.Motivos.Count==0&&
            NoAuthority(ready)&&Redacted(ready)&&!AsaasProductionRuntimePolicy.Avaliar(Config(Values())).PodeOperar&&
            !AsaasMigrationGate.PodeMigrarAutomaticamente(Config(Values())),"Configuracao declarada completa permanece NO-GO");
        var missing=AsaasProductionOperationalPreflight.Avaliar(new ConfigurationBuilder().Build());
        Check(!missing.ConfiguracaoPreparada&&missing.Motivos.Count>=8&&NoAuthority(missing)&&Redacted(missing),
            "Configuracao vazia falha fechada");

        var v=Values();v["Asaas:Environment"]="Sandbox";
        Check(Blocked(v,"AMBIENTE_PRODUCTION_OBRIGATORIO"),"Ambiente Sandbox recusado");
        v=Values();v["Asaas:Enabled"]="true";
        Check(Blocked(v,"LEGADO_DEVE_ESTAR_DESATIVADO"),"Gate legado continua desativado");
        Check(SandboxFlags.All(flag=>{var d=Values();d.Remove("Asaas:"+flag);return Blocked(d,"FLAGS_SANDBOX_NAO_DESATIVADAS");}),
            "Toda flag Sandbox deve estar explicitamente falsa");
        Check(OperationalFlags.All(flag=>{var d=Values();d["Asaas:Production:"+flag]="true";return Blocked(d,"FLAGS_OPERACIONAIS_NAO_DESATIVADAS");}),
            "Toda capacidade operacional permanece NO-GO");
        Check(OperationalFlags.All(flag=>{var d=Values();d.Remove("Asaas:Production:"+flag);return Blocked(d,"FLAGS_OPERACIONAIS_NAO_DESATIVADAS");}),
            "Flags operacionais ausentes nao presumem preparo");
        Check(SimulationFlags.All(flag=>{var d=Values();d["Asaas:Production:"+flag]="true";return Blocked(d,"FLAGS_ENSAIO_NAO_DESATIVADAS");}),
            "Nenhuma porta de ensaio ativa em configuracao operacional");
        Check(new[]{"Asaas:ApiKey","Asaas:Sandbox:ApiKey","Asaas:WebhookAuthToken","Asaas:Sandbox:AccountIdentity","Asaas:Sandbox:RemoteAccountId"}
            .All(key=>{var d=Values();d[key]="PRIVATE_SLOT_CROSSED";return Blocked(d,"CREDENCIAIS_OU_IDENTIDADES_SANDBOX_PRESENTES");}),
            "Slots legados/Sandbox segregados");

        v=Values();v["Asaas:Production:AccountIdentity"]=v["Asaas:DatabaseIdentity"];
        Check(Blocked(v,"IDENTIDADES_BANCO_CONTA_INVALIDAS"),"Identidades internas distintas");
        Check(new[]{null,"account_synthetic","ACCOUNT_SYNTHETIC","PRIVATE invalid",""}.
            All(remote=>{var d=Values();d["Asaas:Production:RemoteAccountId"]=remote;return Blocked(d,"CONTA_REMOTA_INVALIDA");}),
            "Conta remota declarada valida e nao sintetica");
        Check(new[]{null,"(localdb)\\MSSQLLocalDB"," sql.fixture.invalid","PRIVATE_\r\n"}.All(server=>
            {var d=Values();d["Asaas:Production:DatabaseServer"]=server;return Blocked(d,"ALVO_SQL_INVALIDO");}),
            "Servidor ausente, LocalDB ou malformado recusado");
        Check(new[]{null,"master","tempdb","PVHSAUDE_HOMOLOGACAO","PVHSAUDE_AsaasProductionTeste_abc"}.All(db=>
            {var d=Values();d["Asaas:Production:DatabaseName"]=db;return Blocked(d,"ALVO_SQL_INVALIDO");}),
            "Banco de sistema, homologacao e fixture recusados");
        Check(new[]{null,"$aact_hmlg_FICTICIO","$aact_prod_ INVALIDO","$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET",""}.
            All(key=>{var d=Values();d["Asaas:Production:ApiKey"]=key;return Blocked(d,"CHAVE_PRODUCTION_INVALIDA");}),
            "Chave Production separada e formato estrito");
        Check(new[]{null,"curto",KeyFixture,TokenFixture+" "}.
            All(token=>{var d=Values();d["Asaas:Production:WebhookAuthToken"]=token;return Blocked(d,"TOKEN_WEBHOOK_INVALIDO");}),
            "Token webhook dedicado e distinto da chave");

        v=Values();v["ConnectionStrings:DefaultConnection"]=ConnectionFixture.Replace(ServerFixture,"other.fixture.invalid");
        Check(Blocked(v,"CONEXAO_SQL_DIVERGENTE"),"Conexao nao aponta para outro servidor");
        v=Values();v["ConnectionStrings:DefaultConnection"]=ConnectionFixture.Replace(DatabaseFixture,"PRIVATE_DIFFERENT");
        Check(Blocked(v,"CONEXAO_SQL_DIVERGENTE"),"Conexao nao aponta para outro banco");
        Check(new[]{"True","Mandatory","Strict"}.All(mode=>
        {
            var d=Values();d["ConnectionStrings:DefaultConnection"]=ConnectionFixture.Replace("Encrypt=True","Encrypt="+mode);
            var r=AsaasProductionOperationalPreflight.Avaliar(Config(d));
            return r.ConfiguracaoPreparada&&NoAuthority(r)&&Redacted(r);
        }),"Encrypt True Mandatory e Strict aceitos somente com TrustServerCertificate false explicito");
        Check(new[]{ConnectionFixture.Replace("TrustServerCertificate=False","TrustServerCertificate=True"),
            ConnectionFixture.Replace("Encrypt=True","Encrypt=False"),
            ConnectionFixture.Replace("Encrypt=True","Encrypt=Optional"),
            ConnectionFixture.Replace(";TrustServerCertificate=False",""),
            ConnectionFixture.Replace(";Encrypt=True","")}.All(c=>{var d=Values();d["ConnectionStrings:DefaultConnection"]=c;return Blocked(d,"TLS_SQL_INVALIDO");}),
            "TLS estrito e nao confiar certificado explicitamente");
        Check(new[]{ConnectionFixture+";Data Source=other.fixture.invalid",ConnectionFixture+";Server="+ServerFixture,
            ConnectionFixture+";Encrypt=True",ConnectionFixture+";Password=\"unterminated PRIVATE_","PRIVATE_malformed"}.
            All(c=>{var d=Values();d["ConnectionStrings:DefaultConnection"]=c;return Blocked(d,"CONEXAO_SQL_INVALIDA");}),
            "Conexao malformada/duplicada/aliases sem valores em retorno");
        Check(new[]{ConnectionFixture.Replace("fixture-app","sa"),ConnectionFixture.Replace(";Password=\"FICTICIO;nao-segredo\"",""),
            ConnectionFixture+";Integrated Security=True"}.All(c=>{var d=Values();d["ConnectionStrings:DefaultConnection"]=c;return Blocked(d,"IDENTIDADE_SQL_INVALIDA");}),
            "Identidade SQL sem sa, senha ausente ou autenticacao cruzada");
        v=Values();v["Database:AutoMigrateOnStartup"]="true";
        Check(Blocked(v,"MIGRACAO_AUTOMATICA_NAO_DESATIVADA"),"Migracao automatica explicitamente desativada");
        v=Values();v["Asaas:AllowAutomaticMigrations"]="true";
        Check(Blocked(v,"MIGRACAO_AUTOMATICA_NAO_DESATIVADA"),"Permissao legado de migrations nao habilitada");
        var replay=AsaasProductionOperationalPreflight.Avaliar(new ConfigurationBuilder().AddInMemoryCollection(Values().Reverse()).Build());
        Check(JsonSerializer.Serialize(ready)==JsonSerializer.Serialize(replay),"Relatorio fixo determinista e sem segredos");
    }
}