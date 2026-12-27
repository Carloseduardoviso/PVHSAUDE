namespace Web.Services;

/// <summary>Valida ambiente explicitamente, antes de apresentar qualquer link.
/// Production exige texto literal de fatura hospedada; nunca normaliza aliases.</summary>
public static class AsaasCheckoutUiPolicy
{
    public static bool MesmoAmbiente(string? esperado,string? recebido) =>
        esperado is ("Sandbox" or "Production")&&esperado==recebido;
    public static string? UrlSegura(string? esperado,string? recebido,string? url,string? meio)
    {
        if(!MesmoAmbiente(esperado,recebido)||url is null||url.Length>2048||url.Any(char.IsControl)||url.Contains('\\')||
            meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))return null;
        bool Id(string value)=>value.Length is >=4 and <=256 && value.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
        if(esperado=="Production")
        {
            const string a="https://www.asaas.com/i/",b="https://asaas.com/i/";
            var p=url.StartsWith(a,StringComparison.Ordinal)?a:url.StartsWith(b,StringComparison.Ordinal)?b:null;
            return p is not null&&Id(url[p.Length..])?url:null;
        }
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps||uri.Host!="sandbox.asaas.com"||
            uri.Port!=443||!string.IsNullOrEmpty(uri.UserInfo))return null;
        if(meio=="CREDIT_CARD"&&(!uri.AbsolutePath.StartsWith("/i/",StringComparison.Ordinal)||!Id(uri.AbsolutePath[3..])||
            !string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment)))return null;
        return uri.AbsoluteUri;
    }
}