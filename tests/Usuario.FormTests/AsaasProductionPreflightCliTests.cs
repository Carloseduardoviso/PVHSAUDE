using System.Diagnostics;
using System.Text.Json;
using PVHSAUDE.Api.Services;

internal static class AsaasProductionPreflightCliTests
{
    private const string FileFlag="--asaas-production-preflight-file";
    private const string EnvFlag="--asaas-production-preflight-env";
    private static readonly string[] NoAuthority=
    ["PodeOperar","IdentidadeBancoVerificada","ContaRemotaVerificada","WebhookHomologado",
     "MigracaoOperacionalVerificada","HomologacaoIndependente","AtivacaoAutorizada"];
    private static readonly string[] OutputKeys=[.."Motivos ConfiguracaoPreparada Estado".Split(' '),..NoAuthority];

    private static void Check(bool condition,string label)
    {
        if(!condition)throw new Exception("FAIL: "+label);
        Console.WriteLine("PASS: "+label);
    }

    private sealed record Invocation(int Exit,string Stdout,string Stderr);
    private static async Task<Invocation> Invoke(string dll,string root,string[] args,Dictionary<string,string?>? declared=null)
    {
        var host=Environment.ProcessPath;
        if(host is null||!string.Equals(Path.GetFileNameWithoutExtension(host),"dotnet",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Teste exige host dotnet explicito.");
        var psi=new ProcessStartInfo(host)
        {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=root
        };
        psi.ArgumentList.Add(dll);
        foreach(var arg in args)psi.ArgumentList.Add(arg);
        // Never inherit user configuration, credentials or external services.
        psi.Environment.Clear();
        if(OperatingSystem.IsWindows())
        {
            var systemRoot=Environment.GetEnvironmentVariable("SystemRoot");
            if(!string.IsNullOrEmpty(systemRoot))psi.Environment["SystemRoot"]=systemRoot;
        }
        foreach(var name in new[]{"TEMP","TMP","HOME","USERPROFILE","APPDATA","LOCALAPPDATA","DOTNET_CLI_HOME"})
            psi.Environment[name]=root;
        psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        psi.Environment["DOTNET_NOLOGO"]="1";
        psi.Environment["DOTNET_ENVIRONMENT"]="Production";
        psi.Environment["ASPNETCORE_ENVIRONMENT"]="Production";
        // Sentinel: if host startup is ever accidentally reached, fail before
        // any database connection (Asaas disabled in ready env fixture) / host.
        psi.Environment["DataProtection__KeyDirectory"]="not-absolute-fixture";
        if(declared is null)
        {
            // File mode must ignore these poisoned synthetic variables; the
            // legacy startup policy would refuse RuntimeEnabled before SQL.
            psi.Environment["Asaas__Environment"]="Sandbox";
            psi.Environment["Asaas__Production__RuntimeEnabled"]="true";
            psi.Environment["Asaas__Enabled"]="true";
            psi.Environment["ConnectionStrings__DefaultConnection"]="PRIVATE_POISON_NOT_A_CONNECTION";
        }
        else
        {
            foreach(var (key,value) in declared)
                if(value is not null)psi.Environment[key.Replace(":","__")]=value;
        }

        using var process=Process.Start(psi)??throw new InvalidOperationException("Processo de teste indisponivel.");
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var stdout=process.StandardOutput.ReadToEndAsync(deadline.Token);
        var stderr=process.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
            return new(process.ExitCode,await stdout,await stderr);
        }
        catch(OperationCanceledException)
        {
            if(!process.HasExited){process.Kill(entireProcessTree:true);await process.WaitForExitAsync();}
            throw new InvalidOperationException("Timeout do subprocesso de teste ficticio.");
        }
    }

    private static bool Output(Invocation r,int expectedExit,bool prepared,string? reason=null)
    {
        if(r.Exit!=expectedExit||r.Stderr.Length!=0||r.Stdout.Length>8192||
            r.Stdout.Contains("PRIVATE_",StringComparison.Ordinal)||r.Stdout.Contains("fixture",StringComparison.OrdinalIgnoreCase)||
            r.Stdout.Contains("FICTICIO",StringComparison.Ordinal)||r.Stdout.Contains("PVHSAUDE_Production_Declarado",StringComparison.Ordinal))
            return false;
        try
        {
            using var json=JsonDocument.Parse(r.Stdout);
            var obj=json.RootElement;
            if(obj.ValueKind!=JsonValueKind.Object||
                !obj.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal)
                    .SequenceEqual(OutputKeys.Order(StringComparer.Ordinal),StringComparer.Ordinal))return false;
            if(obj.GetProperty("ConfiguracaoPreparada").GetBoolean()!=prepared||
                obj.GetProperty("Estado").GetString()!=(prepared?"CONFIGURACAO_DECLARADA_PRONTA_NO_GO":"CONFIGURACAO_PENDENTE_NO_GO")||
                NoAuthority.Any(key=>obj.GetProperty(key).GetBoolean()))return false;
            var motives=obj.GetProperty("Motivos").EnumerateArray().Select(x=>x.GetString()).ToArray();
            if(motives.Any(x=>string.IsNullOrEmpty(x)||x.Any(c=>c is not (>= 'A' and <= 'Z' or '_'))))return false;
            return prepared?motives.Length==0:motives.Length>0&&(reason is null||motives.Contains(reason,StringComparer.Ordinal));
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException){return false;}
    }

    public static async Task Run(string[] args)
    {
        Check(AsaasProductionPreflightCli.Solicitado([FileFlag])&&AsaasProductionPreflightCli.Solicitado([EnvFlag])&&
            AsaasProductionPreflightCli.Solicitado(["--other","--ASAAS-PRODUCTION-PREFLIGHT-typo"])&&
            !AsaasProductionPreflightCli.Solicitado(["--criar-administrador"]),"Despacho reservado antes de startup");
        if(args.Length!=2||args[0]!="--asaas-production-preflight-cli"||!Path.IsPathFullyQualified(args[1])||
            !string.Equals(Path.GetFileName(args[1]),"PVHSAUDE.Api.dll",StringComparison.Ordinal)||!File.Exists(args[1]))
            throw new InvalidOperationException("Teste exige DLL API isolada explicita.");
        var dll=Path.GetFullPath(args[1]);
        var tempRoot=Path.GetFullPath(Path.GetTempPath());
        var root=Path.Combine(tempRoot,"pvh-preflight-cli-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var path=Path.Combine(root,"declared.json");
            var values=AsaasProductionOperationalPreflightTests.Values();
            var contents=JsonSerializer.Serialize(values);
            File.WriteAllText(path,contents);
            var ready=await Invoke(dll,root,[FileFlag,path]);
            Check(Output(ready,0,true),"Arquivo declarado pronto NO-GO ignora ambiente envenenado");
            Check(File.ReadAllText(path)==contents,"Arquivo de configuracao ficticio permanece inalterado");

            var empty=Path.Combine(root,"empty.json");File.WriteAllText(empty,"{}");
            Check(Output(await Invoke(dll,root,[FileFlag,empty]),2,false,"AMBIENTE_PRODUCTION_OBRIGATORIO"),
                "Arquivo vazio pendente sem startup");
            Check(Output(await Invoke(dll,root,[EnvFlag],values),0,true),
                "Modo ambiente explicito usa somente slots ficticios permitidos");
            Check(Output(await Invoke(dll,root,[EnvFlag]),2,false,"AMBIENTE_PRODUCTION_OBRIGATORIO"),
                "Modo ambiente pendente nunca habilita startup");
            Check(Output(await Invoke(dll,root,[FileFlag]),3,false,"CLI_ARGUMENTOS_INVALIDOS")&&
                Output(await Invoke(dll,root,[FileFlag,path,"PRIVATE_ARG"]),3,false,"CLI_ARGUMENTOS_INVALIDOS")&&
                Output(await Invoke(dll,root,["--ASAAS-PRODUCTION-PREFLIGHT-FILE",path]),3,false,"CLI_ARGUMENTOS_INVALIDOS")&&
                Output(await Invoke(dll,root,[EnvFlag,FileFlag,path]),3,false,"CLI_ARGUMENTOS_INVALIDOS"),
                "Argumentos invalidos do namespace reservado nao iniciam host");
            Check(Output(await Invoke(dll,root,[FileFlag,"declared.json"]),3,false,"CLI_ARQUIVO_INVALIDO")&&
                Output(await Invoke(dll,root,[FileFlag,Path.Combine(root,"missing.json")]),3,false,"CLI_ARQUIVO_INVALIDO"),
                "Caminho relativo ou arquivo ausente recusado");
            var bad=Path.Combine(root,"bad.json");
            foreach(var payload in new[]{"{","{\"Asaas:Environment\":\"Production\",\"Asaas:Environment\":\"Sandbox\"}",
                "{\"Asaas:Environment\":\"Production\",\"asaas:environment\":\"Sandbox\"}",
                "{\"PRIVATE_UNKNOWN\":\"PRIVATE_VALUE\"}","{\"Asaas:Environment\":{\"PRIVATE_X\":\"PRIVATE_Y\"}}",
                "{\"Asaas:Environment\":123}","[{}]","{\"Asaas:Environment\":true,}"})
            {
                File.WriteAllText(bad,payload);
                if(!Output(await Invoke(dll,root,[FileFlag,bad]),3,false,"CLI_JSON_INVALIDO"))
                    throw new Exception("FAIL: JSON estrito");
            }
            Console.WriteLine("PASS: JSON malformado duplicado desconhecido aninhado numero array e trailing comma recusados");
            File.WriteAllText(bad,new string('X',65537));
            Check(Output(await Invoke(dll,root,[FileFlag,bad]),3,false,"CLI_ARQUIVO_INVALIDO"),
                "Arquivo acima do limite recusado");
            File.WriteAllText(bad,"{\"Asaas:Environment\":\""+new string('X',8193)+"\"}");
            Check(Output(await Invoke(dll,root,[FileFlag,bad]),3,false,"CLI_JSON_INVALIDO"),
                "Valor acima do limite recusado");
            Check(Directory.EnumerateFileSystemEntries(root).Count()==3&&File.ReadAllText(path)==contents,
                "Subprocessos nao criaram logs configuracoes ou artefatos");
        }
        finally
        {
            var resolvedRoot=Path.GetFullPath(root);
            if(!string.Equals(Path.GetDirectoryName(resolvedRoot),tempRoot.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar),
                OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
                !Path.GetFileName(root).StartsWith("pvh-preflight-cli-",StringComparison.Ordinal)||
                (File.GetAttributes(resolvedRoot)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidOperationException("Limpeza de fixture recusada.");
            Directory.Delete(resolvedRoot,true);
        }
        Check(!Directory.Exists(root),"Limpeza integral da fixture privada");
    }
}