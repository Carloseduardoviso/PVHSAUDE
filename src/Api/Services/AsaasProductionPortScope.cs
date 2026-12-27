using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>Escopo local sintetico, sem segredo ou permissao operacional.</summary>
internal sealed record AsaasProductionPortScope(Guid Db, Guid Conta)
{
    internal const string ContaRemota = "account_synthetic";
    private const string ChaveFicticia = "$aact_prod_fake_not_a_secret";

    internal static AsaasProductionPortScope Exigir(IConfiguration config, string flag)
    {
        if (flag is not ("IngressSimulationEnabled" or "WorkerSimulationEnabled") ||
            !AsaasProductionRuntimePolicy.Avaliar(config).ConfiguracaoCoerente ||
            !AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:" + flag]) ||
            config["Asaas:Production:RemoteAccountId"] != ContaRemota ||
            config.GetValue<bool>("Asaas:Production:ReadOnlyProbeEnabled") ||
            config.GetValue<bool>("Asaas:Production:EmissionSimulationEnabled") ||
            !string.IsNullOrEmpty(config["Asaas:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:Sandbox:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:Production:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:WebhookAuthToken"]) ||
            !Guid.TryParse(config["Asaas:DatabaseIdentity"], out var db) || db == Guid.Empty ||
            !Guid.TryParse(config["Asaas:Production:AccountIdentity"], out var conta) || conta == Guid.Empty || conta == db)
            throw new InvalidOperationException("Porta Production de ensaio desabilitada ou escopo invalido.");
        return new(db, conta);
    }

    internal void Revalidar(IConfiguration config, string flag)
    {
        if (this != Exigir(config, flag))
            throw new InvalidOperationException("Escopo Production de ensaio alterado.");
    }

    // O cliente GET existente recebe exclusivamente configuracao sintetica em memoria.
    // Nenhum slot de credencial operacional e copiado para o transporte.
    internal IConfiguration ConfigConsulta()
    {
        var values = new Dictionary<string, string?>
        {
            ["Asaas:Environment"] = AsaasEnvironmentPolicy.Production, ["Asaas:Enabled"] = "false",
            ["Asaas:Production:ReadOnlyProbeEnabled"] = "true",
            ["Asaas:Production:ApiKey"] = ChaveFicticia,
            ["Asaas:Production:RemoteAccountId"] = ContaRemota,
            ["Asaas:DatabaseIdentity"] = Db.ToString(),
            ["Asaas:Production:AccountIdentity"] = Conta.ToString()
        };
        foreach (var flag in AsaasProductionRuntimePolicy.SandboxFlags)
            values["Asaas:" + flag] = "false";
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}