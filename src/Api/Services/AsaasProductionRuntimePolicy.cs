using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>Diagnostico de configuracao apenas; nao prova identidade SQL ou remota nem homologacao.</summary>
public sealed record AsaasProductionRuntimeReadiness(bool Solicitado, bool ConfiguracaoCoerente)
{
    public bool PodeOperar => false;
}

/// <summary>Gate Production fechado nesta versao, inclusive com configuracao completa.</summary>
public static class AsaasProductionRuntimePolicy
{
    private const string Flag = "Asaas:Production:RuntimeEnabled";
    internal static readonly string[] SandboxFlags =
    [
        "SandboxWritesEnabled", "SandboxCheckoutEnabled", "SandboxPublicCheckoutEnabled",
        "SandboxMensalidadeCheckoutEnabled", "SandboxSegundaViaBeneficiarioEnabled",
        "SandboxWebhooksEnabled", "SandboxFinancialPostingEnabled", "SandboxWorkerEnabled",
        "SandboxReadProbeEnabled"
    ];

    internal static bool ExplicitamenteFalso(string? value) =>
        string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
    internal static bool ExplicitamenteVerdadeiro(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    private static bool AusenteOuFalso(string? value) => value is null || ExplicitamenteFalso(value);

    // Invocado pela validacao de startup, sem modificar os flags legados.
    internal static void ExigirRuntimeDesativado(IConfiguration config)
    {
        if (!AusenteOuFalso(config[Flag]))
            throw new InvalidOperationException("Runtime Production nao liberado nesta versao.");
    }

    public static AsaasProductionRuntimeReadiness Avaliar(IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var solicitado = ExplicitamenteVerdadeiro(config[Flag]);
        try
        {
            AsaasEnvironmentPolicy.Validate(config);
            var coerente = config["Asaas:Environment"] == AsaasEnvironmentPolicy.Production &&
                ExplicitamenteFalso(config["Asaas:Enabled"]) &&
                SandboxFlags.All(flag => ExplicitamenteFalso(config["Asaas:" + flag])) &&
                string.IsNullOrEmpty(config["Asaas:Sandbox:ApiKey"]) &&
                Guid.TryParse(config["Asaas:DatabaseIdentity"], out var db) && db != Guid.Empty &&
                Guid.TryParse(config["Asaas:Production:AccountIdentity"], out var conta) && conta != Guid.Empty && conta != db;
            return new(solicitado, coerente);
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            return new(solicitado, false);
        }
    }
}