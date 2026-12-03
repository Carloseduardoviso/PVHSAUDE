using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Web.Areas.Beneficiario.Controllers;

internal static class CarteirinhaPermissoesTests
{
    public static void Run()
    {
        var controller = typeof(MinhaAreaController);
        var authorize = controller.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().Single();
        Check(authorize.Roles == "Beneficiario", "Area da carteirinha restrita ao papel Beneficiario");
        Check(authorize.AuthenticationSchemes == "PVHSAUDE.Beneficiario", "Area utiliza esquema de autenticacao do beneficiario");
        var cache = controller.GetCustomAttributes(typeof(ResponseCacheAttribute), true).Cast<ResponseCacheAttribute>().Single();
        Check(cache.NoStore && cache.Location == ResponseCacheLocation.None, "Pagina da carteirinha nao permite armazenamento em cache");
        var token = typeof(PVHSAUDE.Api.Controllers.AcessoBeneficiarioController).GetMethod("TokenCarteirinha")!;
        var tokenAuthorize = token.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().Single();
        Check(tokenAuthorize.Roles == "Beneficiario", "Endpoint de QR Code exige papel Beneficiario");
        var tokenCache = token.GetCustomAttributes(typeof(ResponseCacheAttribute), true).Cast<ResponseCacheAttribute>().Single();
        Check(tokenCache.NoStore && tokenCache.Location == ResponseCacheLocation.None, "Endpoint de QR Code nao permite cache");
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
}
