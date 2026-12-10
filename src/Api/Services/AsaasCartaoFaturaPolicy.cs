namespace PVHSAUDE.Api.Services;

/// <summary>
/// Cartao: somente fatura hospedada Asaas Sandbox. Nunca recebe PAN, CVV,
/// vencimento ou token de cartao. Liberacao Production requer outro gate.
/// </summary>
public static class AsaasCartaoFaturaPolicy
{
    public static string? UrlSandboxSegura(string? endereco)
    {
        if (string.IsNullOrWhiteSpace(endereco) || endereco.Length > 2048 ||
            endereco.Any(char.IsControl) || endereco.Contains('\\') ||
            !Uri.TryCreate(endereco, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 ||
            !string.Equals(uri.Host, "sandbox.asaas.com", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
            return null;

        // A Fatura Asaas usa /i/{identificador}; nunca permitir URL de
        // redirecionamento, recursos arbitrarios ou rotas codificadas.
        var path = uri.AbsolutePath;
        if (!path.StartsWith("/i/", StringComparison.Ordinal)) return null;
        var identificador = path.AsSpan(3);
        if (identificador.Length is < 4 or > 256 ||
            !identificador.ToArray().All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return null;
        return uri.AbsoluteUri;
    }
}
