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
    AsaasAssinaturaRecorrenciaPreviaService previa,
    AsaasAssinaturaReservaService reserva) : ControllerBase
{
    private bool Autorizado =>
        User.IsInRole("Administrador") &&
        AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Configurar);

    private bool Identidade(out Guid id) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out id) &&
        id != Guid.Empty;

    public sealed record CancelamentoRascunhoVm(string Justificativa);

    [HttpPost("contratos/{contratoId:guid}/preparar")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Preparar(Guid contratoId, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!Identidade(out _)) return Unauthorized();
        if (!reserva.Habilitado) return StatusCode(503);
        if (contratoId == Guid.Empty) return BadRequest();
        try
        {
            var registro = await reserva.PrepararAsync(contratoId, ct);
            return Ok(new { registro.Id, registro.ContratoId, registro.Estado,
                registro.ReferenciaExterna, registro.AssinaturaAsaasId,
                registro.CriadoEmUtc });
        }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }

    [HttpPost("contratos/{contratoId:guid}/cancelar-rascunho")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> CancelarRascunho(
        Guid contratoId, [FromBody] CancelamentoRascunhoVm? pedido,
        CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!Identidade(out var responsavelId)) return Unauthorized();
        if (!reserva.Habilitado) return StatusCode(503);
        if (contratoId == Guid.Empty || pedido is null ||
            string.IsNullOrWhiteSpace(pedido.Justificativa) ||
            pedido.Justificativa.Length is < 12 or > 500 ||
            pedido.Justificativa.Any(char.IsControl)) return BadRequest();
        try
        {
            return await reserva.CancelarPreparadaAsync(
                contratoId, responsavelId, pedido.Justificativa, ct)
                ? NoContent() : NotFound();
        }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }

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
