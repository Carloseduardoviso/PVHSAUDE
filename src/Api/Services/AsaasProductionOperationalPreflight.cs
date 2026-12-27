using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Diagnostico local e somente declarativo do preparo Production avulso.
/// Nao carrega configuracao externa, nao conecta SQL, conta ou webhook,
/// nao instancia transporte e nunca libera o gate operacional existente.
/// </summary>
public static class AsaasProductionOperationalPreflight
{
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
    private static readonly string[] SandboxSlots=
    [
        "Asaas:ApiKey","Asaas:Sandbox:ApiKey","Asaas:WebhookAuthToken",
        "Asaas:Sandbox:AccountIdentity","Asaas:Sandbox:RemoteAccountId","Asaas:Sandbox:WebhookAuthToken"
    ];

    public sealed record Report(IReadOnlyList<string> Motivos)
    {
        public bool ConfiguracaoPreparada=>Motivos.Count==0;
        public string Estado=>ConfiguracaoPreparada?"CONFIGURACAO_DECLARADA_PRONTA_NO_GO":"CONFIGURACAO_PENDENTE_NO_GO";
        public bool PodeOperar=>false;
        public bool IdentidadeBancoVerificada=>false;
        public bool ContaRemotaVerificada=>false;
        public bool WebhookHomologado=>false;
        public bool MigracaoOperacionalVerificada=>false;
        public bool HomologacaoIndependente=>false;
        public bool AtivacaoAutorizada=>false;
    }

    public static Report Avaliar(IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var reasons=new SortedSet<string>(StringComparer.Ordinal);
        void Require(bool condition,string code){if(!condition)reasons.Add(code);}
        bool Off(string name)=>AsaasProductionRuntimePolicy.ExplicitamenteFalso(config[name]);

        try
        {
            Require(config["Asaas:Environment"]==AsaasEnvironmentPolicy.Production,"AMBIENTE_PRODUCTION_OBRIGATORIO");
            Require(Off("Asaas:Enabled"),"LEGADO_DEVE_ESTAR_DESATIVADO");
            Require(AsaasProductionRuntimePolicy.SandboxFlags.All(f=>Off("Asaas:"+f)),"FLAGS_SANDBOX_NAO_DESATIVADAS");
            Require(OperationalFlags.All(f=>Off("Asaas:Production:"+f)),"FLAGS_OPERACIONAIS_NAO_DESATIVADAS");
            Require(SimulationFlags.All(f=>Off("Asaas:Production:"+f)),"FLAGS_ENSAIO_NAO_DESATIVADAS");
            Require(SandboxSlots.All(k=>string.IsNullOrEmpty(config[k])),"CREDENCIAIS_OU_IDENTIDADES_SANDBOX_PRESENTES");
            Require(Off("Asaas:AllowAutomaticMigrations")&&Off("Database:AutoMigrateOnStartup"),
                "MIGRACAO_AUTOMATICA_NAO_DESATIVADA");

            var dbOk=ValidGuid(config["Asaas:DatabaseIdentity"],out var db);
            var accountOk=ValidGuid(config["Asaas:Production:AccountIdentity"],out var account);
            Require(dbOk&&accountOk&&db!=account,"IDENTIDADES_BANCO_CONTA_INVALIDAS");
            var remote=config["Asaas:Production:RemoteAccountId"];
            Require(remote is {Length:>0 and <=150}&&!string.Equals(remote,"account_synthetic",StringComparison.OrdinalIgnoreCase)&&
                remote.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_'),"CONTA_REMOTA_INVALIDA");

            var server=config["Asaas:Production:DatabaseServer"];
            var database=config["Asaas:Production:DatabaseName"];
            var targetOk=ValidServer(server)&&ValidDatabase(database);
            Require(targetOk,"ALVO_SQL_INVALIDO");

            var key=config["Asaas:Production:ApiKey"];
            Require(key is {Length:>11 and <=512}&&key.StartsWith("$aact_prod_",StringComparison.Ordinal)&&
                key!=AsaasProductionRuntimeScope.TokenFicticio&&key.All(c=>char.IsAsciiLetterOrDigit(c)||c is '$' or '_' or '-'),
                "CHAVE_PRODUCTION_INVALIDA");
            var token=config["Asaas:Production:WebhookAuthToken"];
            Require(token is {Length:>=32 and <=255}&&!token.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c))&&
                token!=AsaasProductionWebhookEnsaioStore.TokenEnsaio&&!string.Equals(token,key,StringComparison.Ordinal),
                "TOKEN_WEBHOOK_INVALIDO");
            var connection=config.GetConnectionString("DefaultConnection");
            if(!TryParseConnection(connection,out var sql)||sql is null)reasons.Add("CONEXAO_SQL_INVALIDA");
            else
            {
                Require(targetOk&&string.Equals(sql.DataSource,server,StringComparison.OrdinalIgnoreCase)&&
                    string.Equals(sql.InitialCatalog,database,StringComparison.Ordinal)&&string.IsNullOrEmpty(sql.AttachDBFilename)&&
                    string.IsNullOrEmpty(sql.FailoverPartner)&&!sql.UserInstance,"CONEXAO_SQL_DIVERGENTE");
                Require(TlsSqlValido(sql),"TLS_SQL_INVALIDO");
                // An explicitly separate identity remains a declaration: no
                // authentication, effective SQL privileges or secret custody proved.
                var user=sql.UserID;
                var secret=sql.Password;
                Require(sql.Authentication==SqlAuthenticationMethod.NotSpecified&&
                    (sql.IntegratedSecurity?string.IsNullOrEmpty(user)&&string.IsNullOrEmpty(secret):
                        user is {Length:>0 and <=128}&&user.Trim()==user&&!user.Any(char.IsControl)&&
                        !string.Equals(user,"sa",StringComparison.OrdinalIgnoreCase)&&
                        !string.IsNullOrWhiteSpace(secret)&&secret.Length<=1024),
                    "IDENTIDADE_SQL_INVALIDA");
            }
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or FormatException or NotSupportedException)
        {
            // Never surface provider exceptions, parsed strings, values or details.
            reasons.Add("CONFIGURACAO_ILEGIVEL");
        }

        return new(Array.AsReadOnly(reasons.ToArray()));
    }

    // Shared with the operational SQL scope; the typed option is authoritative.
    // SqlClient serializes Mandatory as "True", not "Mandatory".
    internal static bool TlsSqlValido(SqlConnectionStringBuilder sql)=>
        sql.ShouldSerialize("Encrypt")&&sql.ShouldSerialize("TrustServerCertificate")&&!sql.TrustServerCertificate&&
        (sql.Encrypt.Equals(SqlConnectionEncryptOption.Mandatory)||sql.Encrypt.Equals(SqlConnectionEncryptOption.Strict));

    private static bool ValidGuid(string? value,out Guid guid)
    {
        guid=Guid.Empty;
        return value is {Length:36}&&Guid.TryParseExact(value,"D",out guid)&&guid!=Guid.Empty&&
            string.Equals(value,guid.ToString("D"),StringComparison.OrdinalIgnoreCase);
    }

    private static bool ValidServer(string? value)=>value is {Length:>0 and <=256}&&value.Trim()==value&&
        !value.Any(char.IsControl)&&!value.StartsWith("(localdb)",StringComparison.OrdinalIgnoreCase);
    private static bool ValidDatabase(string? value)=>value is {Length:>0 and <=128}&&value.Trim()==value&&
        !value.Any(char.IsControl)&&!new[]{"master","model","msdb","tempdb"}.Contains(value,StringComparer.OrdinalIgnoreCase)&&
        !value.StartsWith("PVHSAUDE_AsaasProductionTeste_",StringComparison.OrdinalIgnoreCase)&&
        !value.Contains("sandbox",StringComparison.OrdinalIgnoreCase)&&!value.Contains("homolog",StringComparison.OrdinalIgnoreCase);

    private static bool TryParseConnection(string? value,out SqlConnectionStringBuilder? sql)
    {
        sql=null;
        if(value is not {Length:>0 and <=8192}||value.Any(char.IsControl))return false;
        try
        {
            // The BCL parses the complete string. The bounded tokenizer only
            // counts explicit top-level entries so duplicate exact keys or
            // synonymous SQL keys cannot silently become last-one-wins.
            var entryCount=CountEntries(value);
            if(entryCount is <1 or >64)return false;
            var raw=new DbConnectionStringBuilder{ConnectionString=value};
            if(raw.Count!=entryCount)return false;
            var parsed=new SqlConnectionStringBuilder(value);
            if(parsed.Keys.Cast<string>().Count(parsed.ShouldSerialize)!=entryCount)return false;
            sql=parsed;return true;
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or FormatException or NotSupportedException)
        {return false;}
    }

    private static int CountEntries(string value)
    {
        // Delimiters inside quoted values are not connection-property
        // separators. The BCL below performs all semantic parsing.
        int count=0,start=0;
        char quote='\0';
        for(int i=0;i<value.Length;i++)
        {
            var c=value[i];
            if(quote!='\0')
            {
                if(c==quote)
                {
                    if(i+1<value.Length&&value[i+1]==quote){i++;continue;}
                    quote='\0';
                }
                continue;
            }
            if(c is '\'' or '"'){quote=c;continue;}
            if(c==';')
            {
                if(!value.AsSpan(start,i-start).Trim().IsEmpty)count++;
                start=i+1;
            }
        }
        if(quote!='\0')return -1;
        if(!value.AsSpan(start).Trim().IsEmpty)count++;
        return count;
    }
}