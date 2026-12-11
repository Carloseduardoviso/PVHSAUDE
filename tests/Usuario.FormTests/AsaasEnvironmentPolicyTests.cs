using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;

internal static class AsaasEnvironmentPolicyTests
{
    public static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("FAIL: " + name);
            Console.WriteLine("PASS: " + name);
        }

        static IConfiguration Config(string env, bool enabled = false, string? legacy = null,
            string? sandbox = null, string? production = null, bool sandboxWrites = false,
            string? databaseIdentity = null, string? accountIdentity = null)
        {
            return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Environment"] = env,
                ["Asaas:Enabled"] = enabled.ToString(),
                ["Asaas:ApiKey"] = legacy,
                ["Asaas:Sandbox:ApiKey"] = sandbox,
                ["Asaas:Production:ApiKey"] = production,
                ["Asaas:SandboxWritesEnabled"] = sandboxWrites.ToString(),
                ["Asaas:DatabaseIdentity"] = databaseIdentity ?? "b57f7c31-018e-4a11-9bcf-d9032f9f1ec1",
                ["Asaas:Sandbox:AccountIdentity"] = accountIdentity ?? "d1c6c8f3-a645-4d49-8260-92024dd60619"
            }).Build();
        }

        static void Rejected(IConfiguration config, string name)
        {
            try { AsaasEnvironmentPolicy.Validate(config); throw new Exception("FAIL: " + name); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: " + name); }
        }

        var migracoesDesabilitadas = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "false",
                ["Asaas:AllowAutomaticMigrations"] = "true"
            }).Build();
        Check(AsaasMigrationGate.PodeMigrarAutomaticamente(migracoesDesabilitadas),
            "Asaas desativado mantem migrations anteriores");
        var modoSemMigrations = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "false",
                ["Database:AutoMigrateOnStartup"] = "false"
            }).Build();
        Check(!AsaasMigrationGate.PodeMigrarAutomaticamente(modoSemMigrations),
            "Modo local explicitamente sem migrations evita escrita SQL no startup");
        var producaoInativa = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Environment"] = "Production",
                ["Asaas:Enabled"] = "false",
                ["Database:AutoMigrateOnStartup"] = "true"
            }).Build();
        Check(!AsaasMigrationGate.PodeMigrarAutomaticamente(producaoInativa),
            "Production inativa nao aplica migrations automaticamente");
        var modoPadrao = new ConfigurationBuilder().Build();
        Check(AsaasMigrationGate.PodeMigrarAutomaticamente(modoPadrao),
            "Compatibilidade: padrao sem Asaas mantem migrations anteriores");
        var ativo = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "true"
            }).Build();
        Check(!AsaasMigrationGate.PodeMigrarAutomaticamente(ativo),
            "Asaas ativo nao aplica migration automaticamente");
        var permissaoInsegura = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "true",
                ["Asaas:AllowAutomaticMigrations"] = "true"
            }).Build();
        try
        {
            AsaasMigrationGate.PodeMigrarAutomaticamente(permissaoInsegura);
            throw new Exception("FAIL: Migration automatica Asaas foi aceita");
        }
        catch (InvalidOperationException)
        {
            Console.WriteLine("PASS: Configuracao indevida de migration bloqueada");
        }
        var sandbox = "$aact_hmlg_fake_not_a_secret";
        var production = "$aact_prod_fake_not_a_secret";
        Check(AsaasEnvironmentPolicy.BaseUri("Sandbox").AbsoluteUri == "https://api-sandbox.asaas.com/v3/",
            "Endpoint Sandbox fixo");
        Check(AsaasEnvironmentPolicy.BaseUri("Production").AbsoluteUri == "https://api.asaas.com/v3/",
            "Endpoint Production fixo");
        try { AsaasEnvironmentPolicy.BaseUri("Desconhecido"); throw new Exception("FAIL: ambiente"); }
        catch (InvalidOperationException) { Console.WriteLine("PASS: ambiente desconhecido bloqueado"); }

        AsaasEnvironmentPolicy.Validate(Config("Sandbox", enabled: true, legacy: sandbox));
        Check(true, "Configuracao Sandbox legada preservada");
        AsaasEnvironmentPolicy.Validate(Config("Sandbox", enabled: true, sandbox: sandbox));
        Check(true, "Slot Sandbox separado aceito");
        AsaasEnvironmentPolicy.Validate(Config("Production", production: production));
        Check(true, "Production inativa aceita apenas como preparacao");
        Rejected(Config("Production", enabled: true, production: production),
            "Production ativa bloqueada ate isolamento e aceite");
        Rejected(Config("Production", legacy: sandbox), "Credencial legada bloqueada em Production");
        Rejected(Config("Production", sandboxWrites: true), "Flag de escrita Sandbox bloqueada em Production");
        Rejected(Config("Sandbox", enabled: true, legacy: production), "Chave Production no slot Sandbox rejeitada");
        Rejected(Config("Sandbox", enabled: true, sandbox: production), "Chave Production no slot Sandbox novo rejeitada");
        Rejected(Config("Production", production: sandbox), "Chave Sandbox no slot Production rejeitada");
        Rejected(Config("Sandbox", enabled: true, legacy: sandbox, sandbox: sandbox + "_outro"),
            "Slots Sandbox divergentes rejeitados");
        Rejected(Config("Sandbox", enabled: true, sandbox: sandbox, production: production),
            "Chave Production nao deve entrar na instancia Sandbox ativa");
        Rejected(Config("sandbox"), "Capitalizacao incorreta do ambiente rejeitada");
        Rejected(Config("Sandbox", enabled: true, legacy: sandbox, databaseIdentity: "invalido"),
            "Ambiente ativo exige identidade de banco valida");
        Rejected(Config("Sandbox", enabled: true, legacy: sandbox, databaseIdentity: Guid.Empty.ToString()),
            "Identidade vazia de banco bloqueada");
        Rejected(Config("Sandbox", enabled: true, legacy: sandbox, accountIdentity: "invalido"),
            "Identidade de conta invalida bloqueada");
        var banco = Guid.NewGuid();
        var conta = Guid.NewGuid();
        Check(AsaasDatabaseGuard.Corresponde("Sandbox", banco, conta, "Sandbox", banco, conta),
            "Identidades SQL e configuracao coincidem");
        Check(!AsaasDatabaseGuard.Corresponde("Production", banco, conta, "Sandbox", banco, conta),
            "Banco de outro ambiente bloqueado");
        Check(!AsaasDatabaseGuard.Corresponde("Sandbox", Guid.NewGuid(), conta, "Sandbox", banco, conta),
            "Outro banco bloqueado");
        Check(!AsaasDatabaseGuard.Corresponde("Sandbox", banco, Guid.NewGuid(), "Sandbox", banco, conta),
            "Outra conta bloqueada");
        Check(!AsaasDatabaseGuard.Corresponde("Sandbox", Guid.Empty, conta, "Sandbox", banco, conta),
            "Identidade SQL vazia bloqueada");
        Check(AsaasApiRequestPolicy.CriarUri("Sandbox", "payments/pay_123").AbsoluteUri ==
            "https://api-sandbox.asaas.com/v3/payments/pay_123", "URL de pagamento Sandbox oficial");
        Check(AsaasApiRequestPolicy.CriarUri("Production", "customers?limit=1").AbsoluteUri ==
            "https://api.asaas.com/v3/customers?limit=1", "URL Production mapeada sem enviar HTTP");
        foreach (var rotaInvalida in new[] { "https://evil.example/payments", "//evil.example", "../customers", "/payments", "payments#frag", "payments\\evil", "payments@evil" })
        {
            try
            {
                AsaasApiRequestPolicy.CriarUri("Sandbox", rotaInvalida);
                throw new Exception("FAIL: URL maliciosa foi aceita.");
            }
            catch (ArgumentException) { Console.WriteLine("PASS: rota insegura rejeitada"); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: rota insegura rejeitada"); }
        }
        Check(AsaasApiRequestPolicy.ExigirChaveSandbox(Config("Sandbox", true, legacy: sandbox)) == sandbox,
            "Chave antiga Sandbox funciona durante migracao");
        Check(AsaasApiRequestPolicy.ExigirChaveSandbox(Config("Sandbox", true, sandbox: sandbox)) == sandbox,
            "Chave Sandbox separada funciona");
        Check(AsaasApiRequestPolicy.ExigirChaveSandbox(Config("Sandbox", true, legacy: sandbox, sandbox: sandbox)) == sandbox,
            "Chaves Sandbox iguais sao aceitas");
        foreach (var configuracao in new[]
        {
            Config("Production", production: production),
            Config("Sandbox", true, legacy: production),
            Config("Sandbox", true, legacy: sandbox, sandbox: sandbox + "_divergente"),
            Config("Sandbox", false, legacy: sandbox)
        })
        {
            try
            {
                AsaasApiRequestPolicy.ExigirChaveSandbox(configuracao);
                throw new Exception("FAIL: credencial invalida foi aceita.");
            }
            catch (InvalidOperationException) { Console.WriteLine("PASS: chave/ambiente inseguro bloqueado"); }
        }
    }
}
