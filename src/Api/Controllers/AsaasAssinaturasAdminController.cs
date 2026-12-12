using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

/// <summary>Previa administrativa e somente leitura da recorrencia Asaas Sandbox.</summary>
[ApiController]
[Authorize(Roles = "Administrador")]
[Route("api/integracoes/asaas/admin/assinaturas")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AsaasAssinaturasAdminController(
    AsaasAssinaturaRecorrenciaPreviaService previa) : ControllerBase
{
    [HttpGet("contratos/{contratoId:guid}/previa")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Previa(Guid contratoId, CancellationToken ct)
    {
        if (!User.IsInRole("Administrador") ||
            !AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Configurar))
            return Forbid();
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ||
            id == Guid.Empty) return Unauthorized();
        if (!previa.Habilitado)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (contratoId == Guid.Empty) return BadRequest();
        var resultado = await previa.ConsultarAsync(contratoId, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }
}
