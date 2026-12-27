using System.Security;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Explicit local diagnostic CLI. Invoked before WebApplication.CreateBuilder
/// and every startup effect. Does not use host configuration providers or
/// any connection, transport, secret store or output other than its report.
/// </summary>
public static class AsaasProductionPreflightCli
{
    private const string Prefix="--asaas-production-preflight";
    private const string FileCommand=Prefix+"-file";
    private const string EnvCommand=Prefix+"-env";
    private const int MaxFileBytes=65536;
    private const int MaxValueLength=8192;
    private const int MaxEntries=64;

    private static readonly HashSet<string> AllowedKeys=new([
        "Asaas:Environment","Asaas:Enabled","Asaas:DatabaseIdentity",
        "Asaas:ApiKey","Asaas:Sandbox:ApiKey","Asaas:WebhookAuthToken","Asaas:Sandbox:AccountIdentity",
        "Asaas:Sandbox:RemoteAccountId","Asaas:Sandbox:WebhookAuthToken",
        "Asaas:Production:AccountIdentity","Asaas:Production:RemoteAccountId","Asaas:Production:DatabaseServer",
        "Asaas:Production:DatabaseName","Asaas:Production:ApiKey","Asaas:Production:WebhookAuthToken",
        "Asaas:Production:RuntimeEnabled","Asaas:Production:OperationalEmissionEnabled",
        "Asaas:Production:OperationalIngressEnabled","Asaas:Production:OperationalWorkerEnabled",
        "Asaas:Production:OperationalFinancialPostingEnabled","Asaas:Production:OperationalPublicCheckoutEnabled",
        "Asaas:Production:OperationalMensalidadeCheckoutEnabled","Asaas:Production:OperationalSecondViaEnabled",
        "Asaas:Production:RuntimeValidationEnabled","Asaas:Production:ReadOnlyProbeEnabled",
        "Asaas:Production:EmissionSimulationEnabled","Asaas:Production:HttpContractSimulationEnabled",
        "Asaas:Production:IngressSimulationEnabled","Asaas:Production:WorkerSimulationEnabled",
        "Asaas:AllowAutomaticMigrations","Database:AutoMigrateOnStartup","ConnectionStrings:DefaultConnection",
        ..AsaasProductionRuntimePolicy.SandboxFlags.Select(flag=>"Asaas:"+flag)
    ],StringComparer.Ordinal);

    // Also reserve malformed/prefix variants: a typo in a diagnostics command
    // must not accidentally fall through into API startup.
    public static bool Solicitado(string[] args)=>args.Any(a=>a.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase));

    public static int Executar(string[] args,TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(args);ArgumentNullException.ThrowIfNull(output);
        AsaasProductionOperationalPreflight.Report report;
        int code;
        static AsaasProductionOperationalPreflight.Report Refused(string reason)=>new(Array.AsReadOnly(new[]{reason}));

        try
        {
            Dictionary<string,string?>? values=null;
            if(args.Length==2&&args[0]==FileCommand)
            {
                if(!TryReadLocalFile(args[1],out var bytes))
                {
                    report=Refused("CLI_ARQUIVO_INVALIDO");code=3;
                    return Emit(output,report,code);
                }
                try
                {
                    if(!TryParseJson(bytes!,out values))
                    {
                        report=Refused("CLI_JSON_INVALIDO");code=3;
                        return Emit(output,report,code);
                    }
                }
                finally{Array.Clear(bytes!);}
            }
            else if(args.Length==1&&args[0]==EnvCommand)
            {
                // Explicit mode only. Do not enumerate environment or read
                // appsettings, user-secrets, default configuration or argv.
                values=new Dictionary<string,string?>(StringComparer.Ordinal);
                foreach(var key in AllowedKeys)
                {
                    var value=Environment.GetEnvironmentVariable(key.Replace(":","__"));
                    if(value is not null)
                    {
                        if(value.Length>MaxValueLength)
                        {
                            report=Refused("CLI_ENV_INVALIDO");code=3;
                            return Emit(output,report,code);
                        }
                        values.Add(key,value);
                    }
                }
            }
            else
            {
                report=Refused("CLI_ARGUMENTOS_INVALIDOS");code=3;
                return Emit(output,report,code);
            }

            // In-memory provider only, never a host builder.
            var config=new ConfigurationBuilder().AddInMemoryCollection(values!).Build();
            report=AsaasProductionOperationalPreflight.Avaliar(config);
            code=report.ConfiguracaoPreparada?0:2;
        }
        catch(Exception)
        {
            // A local read, parser or provider error is never emitted to stdout,
            // stderr or logs. No input, paths, exception text or credentials.
            report=Refused("CLI_FALHA_INTERNA");code=3;
        }
        return Emit(output,report,code);
    }

    private static int Emit(TextWriter output,AsaasProductionOperationalPreflight.Report report,int code)
    {
        try{output.WriteLine(JsonSerializer.Serialize(report));return code;}
        catch(Exception){return 3;} // Do not leak exception text on broken output.
    }

    private static bool TryReadLocalFile(string path,out byte[]? bytes)
    {
        bytes=null;
        try
        {
            if(path is not {Length:>0 and <=1024}||path.Any(char.IsControl)||!Path.IsPathFullyQualified(path)||
                path.StartsWith("//",StringComparison.Ordinal)||path.StartsWith("\\\\",StringComparison.Ordinal)||
                !string.Equals(Path.GetFullPath(path),path,StringComparison.Ordinal)||
                !string.Equals(Path.GetExtension(path),".json",StringComparison.OrdinalIgnoreCase))return false;
            if(OperatingSystem.IsWindows())
            {
                if(path.Skip(2).Contains(':')||new DriveInfo(Path.GetPathRoot(path)!).DriveType==DriveType.Network)return false;
            }
            if(!SafeFileAndAncestors(path))return false;
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,FileOptions.SequentialScan);
            if(stream.Length is <=0 or >MaxFileBytes)return false;
            var content=new byte[checked((int)stream.Length)];
            try
            {
                stream.ReadExactly(content);
                if(stream.ReadByte()!=-1||stream.Length!=content.Length||!SafeFileAndAncestors(path))
                    return false;
                bytes=content;return true;
            }
            finally{if(bytes is null)Array.Clear(content);}
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {return false;}
    }

    private static bool SafeFileAndAncestors(string path)
    {
        const FileAttributes blocked=FileAttributes.ReparsePoint|FileAttributes.Device|FileAttributes.Offline;
        var file=File.GetAttributes(path);
        if((file&(blocked|FileAttributes.Directory))!=0||!File.Exists(path))return false;
        for(DirectoryInfo? directory=new DirectoryInfo(Path.GetDirectoryName(path)!);directory is not null;directory=directory.Parent)
        {
            var attributes=File.GetAttributes(directory.FullName);
            if((attributes&blocked)!=0||(attributes&FileAttributes.Directory)==0)return false;
        }
        return true;
    }

    private static bool TryParseJson(byte[] bytes,out Dictionary<string,string?>? values)
    {
        values=null;
        try
        {
            using var json=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=2});
            if(json.RootElement.ValueKind!=JsonValueKind.Object)return false;
            var entries=new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase);
            foreach(var property in json.RootElement.EnumerateObject())
            {
                if(entries.Count>=MaxEntries||!AllowedKeys.Contains(property.Name)||entries.ContainsKey(property.Name))
                    return false;
                string? value;
                switch(property.Value.ValueKind)
                {
                    case JsonValueKind.String:value=property.Value.GetString();break;
                    case JsonValueKind.True:value="true";break;
                    case JsonValueKind.False:value="false";break;
                    case JsonValueKind.Null:value=null;break;
                    default:return false;
                }
                if(value is not null&&value.Length>MaxValueLength)return false;
                entries.Add(property.Name,value);
            }
            values=entries;return true;
        }
        catch(JsonException){return false;}
    }
}