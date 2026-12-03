using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace PVHSAUDE.Api.Middleware;

public sealed class AuditoriaSegurancaMiddleware(RequestDelegate next, ILogger<AuditoriaSegurancaMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (action is null || action.ControllerName is not ("Auth" or "AcessoBeneficiario"))
        {
            await next(context);
            return;
        }

        var inicio = System.Diagnostics.Stopwatch.GetTimestamp();
        var status = 500;
        try
        {
            await next(context);
            status = context.Response.StatusCode;
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            status = 499;
            throw;
        }
        finally
        {
            Guid? ator = Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
            Guid? alvo = Guid.TryParse(context.Request.RouteValues["usuarioId"]?.ToString(), out var target) ? target : null;
            logger.Log(status >= 400 ? LogLevel.Warning : LogLevel.Information,
                new EventId(8100, "AuditoriaSeguranca"),
                "Seguranca {Controlador}.{Acao} Status={Status} Ator={Ator} Alvo={Alvo} Trace={Trace} DuracaoMs={DuracaoMs}",
                action.ControllerName, action.ActionName, status, ator, alvo,
                context.TraceIdentifier, System.Diagnostics.Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
        }
    }
}
