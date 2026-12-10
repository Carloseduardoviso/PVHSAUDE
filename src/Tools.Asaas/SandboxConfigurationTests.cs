using System.Text.Json;

internal static class SandboxConfigurationTests
{
    private const string Key = "$aact_hmlg_MOCK_TESTE_NAO_REAL";
    private static readonly Dictionary<string, string> Base = new(StringComparer.Ordinal)
    {
        ["Asaas:Sandbox:ApiKey"] = Key,
        ["Asaas:Enabled"] = "true",
        ["Asaas:Environment"] = "Sandbox",
        ["Asaas:SandboxWritesEnabled"] = "false",
        ["Asaas:SandboxFinancialPostingEnabled"] = "false",
        ["Asaas:SandboxWorkerEnabled"] = "false",
        ["Asaas:DatabaseIdentity"] = "b57f7c31-018e-4a11-9bcf-d9032f9f1ec1",
        ["Asaas:Sandbox:AccountIdentity"] = "d1c6c8f3-a645-4d49-8260-92024dd60619",
        ["Asaas:Sandbox:RemoteAccountId"] = "acc_mock_sandbox_123",
        ["Asaas:WebhookAuthToken"] = new string('T',64)
    };

    internal static bool Run()
    {
        int passed = 0;
        var tests = new (string Name,string? Key,string? Value,bool Ready)[]
        {
            ("Configuracao segura",null,null,true),
            ("Credencial Production carregada","Asaas:Production:ApiKey","$aact_prod_mock",false),
            ("Ambiente Production","Asaas:Environment","Production",false),
            ("Credenciais divergentes","Asaas:ApiKey","$aact_hmlg_OUTRO",false),
            ("GUID banco ausente","Asaas:DatabaseIdentity","",false),
            ("GUID conta ausente","Asaas:Sandbox:AccountIdentity","",false),
            ("Identidades iguais","Asaas:Sandbox:AccountIdentity",Base["Asaas:DatabaseIdentity"],false),
            ("ID remoto ausente","Asaas:Sandbox:RemoteAccountId","",false),
            ("ID remoto malformado","Asaas:Sandbox:RemoteAccountId","acc?redirect=evil",false),
            ("Token webhook ausente","Asaas:WebhookAuthToken","",false),
            ("Token webhook igual chave","Asaas:WebhookAuthToken",Key,false),
            ("Worker ativo","Asaas:SandboxWorkerEnabled","true",false),
            ("Escritas habilitadas","Asaas:SandboxWritesEnabled","true",false),
            ("Baixa automatica habilitada","Asaas:SandboxFinancialPostingEnabled","true",false),
            ("Sandbox desabilitado","Asaas:Enabled","false",false),
            ("Chave com prefixo errado","Asaas:Sandbox:ApiKey","$aact_prod_fake",false)
        };
        foreach (var test in tests)
        {
            var data = new Dictionary<string,string>(Base);
            if (test.Key is not null) data[test.Key] = test.Value ?? "";
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(data));
            if (SandboxConfigurationPolicy.IsReady(json.RootElement) != test.Ready)
            {
                Console.Error.WriteLine("FAIL: "+test.Name);
                return false;
            }
            passed++;
            Console.WriteLine("PASS: "+test.Name);
        }
        using (var existing = JsonDocument.Parse("""
        {"Unrelated:Setting":"preservado","Asaas:ApiKey":"$aact_hmlg_ANTIGA","Asaas:SandboxWritesEnabled":"true"}
        """))
        {
            var result = SandboxConfigurationPolicy.PrepareUpdate(existing.RootElement, Key);
            if (result.ContainsKey("Asaas:ApiKey") ||
                !result.TryGetValue("Unrelated:Setting",out var previous) ||
                previous is not JsonElement value || value.GetString() != "preservado" ||
                (string)result["Asaas:Sandbox:ApiKey"]! != Key ||
                (string)result["Asaas:SandboxWritesEnabled"]! != "false" ||
                (string)result["Asaas:SandboxFinancialPostingEnabled"]! != "false" ||
                (string)result["Asaas:SandboxWorkerEnabled"]! != "false")
                return false;
            Console.WriteLine("PASS: atualizacao substitui legado e preserva configuracoes independentes");
            passed++;
        }
        using (var unsafeConfig = JsonDocument.Parse("""
        {"Asaas:Environment":"Production","Asaas:ApiKey":"$aact_prod_mock"}
        """))
        {
            if (SandboxConfigurationPolicy.CanConfigure(unsafeConfig.RootElement,Key)) return false;
            Console.WriteLine("PASS: configuracao Production bloqueada antes de salvar");
            passed++;
        }
        Console.WriteLine($"PASS: {passed}/18 testes C# offline de configuracao; nenhuma credencial real utilizada.");
        return passed == 18;
    }
}
