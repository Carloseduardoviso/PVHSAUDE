using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Prepara URLs Asaas estritamente relativas ao host oficial de cada ambiente.
/// Nao executa requisicoes nem concede acesso financeiro em Production.
/// </summary>
public static class AsaasApiRequestPolicy
{
    public static Uri CriarUri(string ambiente, string rota)
    {
        var baseUri = AsaasEnvironmentPolicy.BaseUri(ambiente);
        if (string.IsNullOrWhiteSpace(rota) || rota.Length > 1024 ||
            rota.StartsWith('/') || rota.Contains("..", StringComparison.Ordinal) ||
            rota.Contains("//", StringComparison.Ordinal) || rota.IndexOfAny(['\\', '#', '@']) >= 0 ||
            rota.Any(char.IsControl) || !Uri.TryCreate(rota, UriKind.Relative, out _))
            throw new ArgumentException("Rota Asaas invalida.", nameof(rota));
        var uri = new Uri(baseUri, rota);
        if (uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
            uri.Port != 443 || !uri.AbsolutePath.StartsWith("/v3/", StringComparison.Ordinal))
            throw new InvalidOperationException("Rota Asaas fora do endpoint autorizado.");
        return uri;
    }

    /// <summary>Consulta segura de disponibilidade dos slots de chave Sandbox.</summary>
    public static bool TemChaveSandbox(IConfiguration configuracao)
    {
        try { return !string.IsNullOrWhiteSpace(ExigirChaveSandbox(configuracao)); }
        catch (InvalidOperationException) { return false; }
    }

    public static bool TemChaveHomologacaoSandbox(IConfiguration configuracao)
    {
        try
        {
            return ExigirChaveSandbox(configuracao).StartsWith("$aact_hmlg_", StringComparison.Ordinal);
        }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>
    /// Compatibilidade temporaria com Asaas:ApiKey no Sandbox. Nao admite
    /// chave Production, nem libera operacoes reais. Nunca registrar chave.
    /// </summary>
    public static string ExigirChaveSandbox(IConfiguration configuracao)
    {
        if (!configuracao.GetValue<bool>("Asaas:Enabled") ||
            configuracao["Asaas:Environment"] != AsaasEnvironmentPolicy.Sandbox)
            throw new InvalidOperationException("Cliente Sandbox desabilitado.");

        var antiga = configuracao["Asaas:ApiKey"];
        var separada = configuracao["Asaas:Sandbox:ApiKey"];
        if (!string.IsNullOrWhiteSpace(antiga) && !string.IsNullOrWhiteSpace(separada) &&
            !string.Equals(antiga, separada, StringComparison.Ordinal))
            throw new InvalidOperationException("Credenciais Sandbox conflitantes.");
        var chave = !string.IsNullOrWhiteSpace(separada) ? separada : antiga;
        if (string.IsNullOrWhiteSpace(chave) || chave.StartsWith("$aact_prod_", StringComparison.Ordinal))
            throw new InvalidOperationException("Credencial Sandbox ausente ou incompatível.");
        return chave;
    }
}
