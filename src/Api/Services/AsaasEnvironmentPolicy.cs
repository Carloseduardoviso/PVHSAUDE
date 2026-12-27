using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Configuracao Asaas com endpoints oficiais fixos, sem HTTP nem permissao financeira.
/// Production permanece inativa ate isolamento de conta/banco e aceite explicito.
/// </summary>
public static class AsaasEnvironmentPolicy
{
    public const string Sandbox = "Sandbox";
    public const string Production = "Production";
    public static readonly Uri SandboxEndpoint = new("https://api-sandbox.asaas.com/v3/");
    public static readonly Uri ProductionEndpoint = new("https://api.asaas.com/v3/");

    public static Uri BaseUri(string environment) => environment switch
    {
        Sandbox => SandboxEndpoint,
        Production => ProductionEndpoint,
        _ => throw new InvalidOperationException("Ambiente Asaas invalido.")
    };

    private static void VerificarFormato(string? key, string prefixo, string ambiente)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (!key.StartsWith(prefixo, StringComparison.Ordinal) ||
            key.Length <= prefixo.Length || key.Any(char.IsWhiteSpace))
            throw new InvalidOperationException("Credencial Asaas incompatível com " + ambiente + ".");
    }

    /// <summary>
    /// Consulta somente as configuracoes; nao retorna segredos e nao efetua requisicoes.
    /// </summary>
    public static void Validate(IConfiguration config)
    {
        AsaasProductionRuntimePolicy.ExigirRuntimeDesativado(config);
        var environment = config["Asaas:Environment"];
        if (environment is not (Sandbox or Production))
            throw new InvalidOperationException("Asaas:Environment deve ser Sandbox ou Production.");

        if (config.GetValue<bool>("Asaas:Production:ReadOnlyProbeEnabled") && environment != Production)
            throw new InvalidOperationException("Diagnostico Production nao pode operar em Sandbox.");

        var legacy = config["Asaas:ApiKey"];
        var sandbox = config["Asaas:Sandbox:ApiKey"];
        var production = config["Asaas:Production:ApiKey"];
        VerificarFormato(legacy, "$aact_hmlg_", Sandbox);
        VerificarFormato(sandbox, "$aact_hmlg_", Sandbox);
        VerificarFormato(production, "$aact_prod_", Production);
        if (!string.IsNullOrWhiteSpace(legacy) && !string.IsNullOrWhiteSpace(sandbox) &&
            !string.Equals(legacy, sandbox, StringComparison.Ordinal))
            throw new InvalidOperationException("Asaas:ApiKey e Asaas:Sandbox:ApiKey divergem.");

        // O cliente legado permanece exclusivamente no Sandbox.
        if (environment == Production)
        {
            if (config.GetValue<bool>("Asaas:Enabled"))
                throw new InvalidOperationException("Production nao liberada: primeiro isolar dados e homologar integracao.");
            if (!string.IsNullOrWhiteSpace(legacy) ||
                config.GetValue<bool>("Asaas:SandboxWritesEnabled") ||
                config.GetValue<bool>("Asaas:SandboxCheckoutEnabled") ||
                config.GetValue<bool>("Asaas:SandboxPublicCheckoutEnabled") ||
                config.GetValue<bool>("Asaas:SandboxMensalidadeCheckoutEnabled") ||
                config.GetValue<bool>("Asaas:SandboxSegundaViaBeneficiarioEnabled") ||
                config.GetValue<bool>("Asaas:SandboxWebhooksEnabled") ||
                config.GetValue<bool>("Asaas:SandboxFinancialPostingEnabled") ||
                config.GetValue<bool>("Asaas:SandboxWorkerEnabled") ||
                config.GetValue<bool>("Asaas:SandboxReadProbeEnabled"))
                throw new InvalidOperationException("Flags ou credencial legadas do Sandbox em Production.");
        }
        if (environment == Sandbox && !string.IsNullOrEmpty(production) &&
            config.GetValue<bool>("Asaas:Enabled"))
            throw new InvalidOperationException("Nao carregar chave Production na instancia Sandbox ativa.");

        // Uma instancia financeira habilitada precisa declarar uma identidade de banco persistente.
        // Nao deduzir ambiente do nome do banco: a marca deve corresponder ao registro SQL.
        if (config.GetValue<bool>("Asaas:Enabled"))
        {
            if (!Guid.TryParse(config["Asaas:DatabaseIdentity"], out var databaseIdentity) ||
                databaseIdentity == Guid.Empty)
                throw new InvalidOperationException("Asaas:DatabaseIdentity obrigatorio para integracao ativa.");
            var contaChave = environment == Sandbox
                ? "Asaas:Sandbox:AccountIdentity"
                : "Asaas:Production:AccountIdentity";
            if (!Guid.TryParse(config[contaChave], out var accountIdentity) ||
                accountIdentity == Guid.Empty)
                throw new InvalidOperationException("Identidade de conta Asaas obrigatoria para integracao ativa.");
        }
    }
}
