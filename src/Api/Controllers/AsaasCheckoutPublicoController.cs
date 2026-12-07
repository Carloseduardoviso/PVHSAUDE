using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

[ApiController, AllowAnonymous, Route("api/integracoes/asaas/checkout-publico")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AsaasCheckoutPublicoController(AsaasCheckoutPublicoService service) : ControllerBase
{
    [HttpGet("disponibilidade"), EnableRateLimiting("login")]
    public IActionResult Disponibilidade() => Ok(new { habilitado = service.Disponivel });

    [HttpPost("solicitacoes"), EnableRateLimiting("login"), RequestSizeLimit(16384)]
    public async Task<IActionResult> Criar(
        [FromHeader(Name = "X-Checkout-Token")] string? token,
        [FromBody] IntencaoVendaEntradaVm dados, CancellationToken ct)
    {
        if (!AsaasCheckoutPublicoService.TokenValido(token)) return BadRequest();
        try { return Ok(await service.CriarAsync(token, dados, ct)); }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }

    [HttpGet("solicitacoes"), EnableRateLimiting("login")]
    public async Task<IActionResult> Consultar(
        [FromHeader(Name = "X-Checkout-Token")] string? token, CancellationToken ct)
    {
        var pedido = await service.ConsultarAsync(token, ct);
        return pedido is null ? NotFound() : Ok(pedido);
    }

    public sealed record EmissaoPedido(string Meio);

    [HttpPost("cobrancas"), EnableRateLimiting("login"), RequestSizeLimit(2048)]
    public async Task<IActionResult> Emitir(
        [FromHeader(Name = "X-Checkout-Token")] string? token,
        [FromBody] EmissaoPedido pedido, CancellationToken ct)
    {
        if (!AsaasCheckoutPublicoService.TokenValido(token)) return NotFound();
        try
        {
            var resultado = await service.EmitirAsync(token, pedido.Meio, ct);
            return resultado is null ? NotFound() : Ok(resultado);
        }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }
}
