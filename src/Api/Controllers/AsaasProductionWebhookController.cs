using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Api.Services;

namespace PVHSAUDE.Api.Controllers;

/// <summary>Ingresso Production segregado, 503 antes de ler corpo quando gate desligado.</summary>
[ApiController,Route("api/integracoes/asaas/production/webhook"),AllowAnonymous]
public sealed class AsaasProductionWebhookController(AsaasProductionRuntimeService runtime):ControllerBase
{
    [HttpPost,EnableRateLimiting("asaas-webhook"),RequestSizeLimit(32768)]
    public async Task<IActionResult> Receber(CancellationToken ct) =>
        StatusCode(await runtime.ReceberAsync(Request,ct));
}