using System.Text.Json;

internal static class SandboxSqlAuditTests
{
    internal static bool Run()
    {
        var original = new Dictionary<string, string>
        {
            ["Asaas:Enabled"] = "true",
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:DatabaseIdentity"] = "a7c96b9b-780a-4704-a657-df1b7b737b20",
            ["Asaas:Sandbox:AccountIdentity"] = "89b02875-2456-46c4-9cbb-45317cf3f2b0",
            ["Asaas:SandboxWritesEnabled"] = "false",
            ["Asaas:SandboxFinancialPostingEnabled"] = "false",
            ["Asaas:SandboxWorkerEnabled"] = "false",
            ["ConnectionStrings:DefaultConnection"] =
                "Server=(localdb)\\MSSQLLocalDB;Database=PVHSAUDE_Asaas_Sandbox_Auditoria_MOCK;Integrated Security=True"
        };
        var scenarios = new (string Name, string? Key, string? Value, bool Expected)[]
        {
            ("Banco isolado reconhecido sem conectar SQL", null, null, true),
            ("Banco operacional geral bloqueado","ConnectionStrings:DefaultConnection",
                "Server=(localdb)\\MSSQLLocalDB;Database=PVHSAUDE;Integrated Security=True",false),
            ("Banco Production bloqueado","ConnectionStrings:DefaultConnection",
                "Server=(localdb)\\MSSQLLocalDB;Database=PVH_Asaas_Production;Integrated Security=True",false),
            ("GUID do banco ausente","Asaas:DatabaseIdentity","",false),
            ("GUID interno da conta invalido","Asaas:Sandbox:AccountIdentity","nao-guid",false),
            ("Worker ativo bloqueado","Asaas:SandboxWorkerEnabled","true",false),
            ("Ambiente Production bloqueado","Asaas:Environment","Production",false),
            ("String de conexao ausente","ConnectionStrings:DefaultConnection","",false)
        };
        foreach (var scenario in scenarios)
        {
            var settings = new Dictionary<string, string>(original);
            if (scenario.Key != null) settings[scenario.Key] = scenario.Value!;
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(settings));
            var result = SandboxSqlAudit.IsSafe(doc.RootElement, out _);
            if (result != scenario.Expected)
            {
                Console.Error.WriteLine("FAIL: " + scenario.Name);
                return false;
            }
            Console.WriteLine("PASS: " + scenario.Name);
        }
        Console.WriteLine("PASS: 8/8 cenarios de auditoria C#; nenhuma conexao efetuada.");
        return true;
    }
}
