using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Api.Controllers;

internal static class EndpointSegurancaTests
{
    public static void Run()
    {
        void Check(bool valido, string titulo)
        {
            if (!valido) throw new Exception("Seguranca de endpoints: " + titulo);
            Console.WriteLine("PASS: Seguranca de endpoints - " + titulo);
        }

        var exemplo = typeof(Api.Controllers.WeatherForecastController);
        Check(exemplo.GetCustomAttribute<AuthorizeAttribute>()?.Roles == "Administrador",
            "endpoint de exemplo nao e publico");

        var upload = typeof(CredenciadosController).GetMethod(nameof(CredenciadosController.UploadImagem))!;
        Check((upload.GetCustomAttribute<RequestSizeLimitAttribute>() as Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata)?.MaxRequestBodySize >= 6_291_456,
            "upload permite margem multipart sem ampliar limite do arquivo");
        Check(upload.GetCustomAttribute<AuthorizeAttribute>()?.Roles == "Administrador,Gestor",
            "upload exige perfil administrativo");

        var campoInterno = typeof(CredenciadosController).GetMethod(nameof(CredenciadosController.Obter))!;
        Check(campoInterno.GetCustomAttribute<ResponseCacheAttribute>()?.NoStore == true,
            "consulta de credenciado impede cache");
        Check(typeof(BeneficiariosController).GetCustomAttribute<ResponseCacheAttribute>()?.NoStore == true,
            "dados de beneficiario impedem cache");
    }
}
