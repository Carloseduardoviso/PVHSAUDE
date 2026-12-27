using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Infra.Data.Base;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

[ApiController, AllowAnonymous, Route("api/integracoes/asaas/checkout-publico")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AsaasCheckoutPublicoController(AsaasCheckoutPublicoService service) : ControllerBase
{
    [HttpGet("disponibilidade"), EnableRateLimiting("login")]
    public IActionResult Disponibilidade() => Ok(new { habilitado = service.Disponivel, ambienteAsaas=service.AmbienteAsaas });
    private bool AmbienteDaSolicitacaoValido()
    {
        var ambiente=service.AmbienteAsaas;
        if(ambiente is not ("Production" or "Sandbox"))return false;
        var h=Request.Headers["X-Checkout-Environment"];
        // Clientes legados Sandbox sem header permanecem apenas Sandbox;
        // Production sempre exige escolha explicita e nunca aceita fallback.
        return h.Count==0?ambiente=="Sandbox":h.Count==1&&h[0]==ambiente;
    }

    // Cotacao somente leitura, calculada a partir do plano no SQL.
    // O preco enviado pelo navegador nunca serve de base para emitir cobranca.
    [HttpGet("parcelamento/opcoes"), EnableRateLimiting("login")]
    public async Task<IActionResult> SimularParcelas(
        [FromQuery] Guid planoId, [FromServices] Context db,
        [FromServices] IConfiguration config, CancellationToken ct)
    {
        if (!AsaasParcelamentoPolicy.Habilitado(config)) return NotFound();
        if (planoId == Guid.Empty) return BadRequest();
        var plano = await db.Planos.AsNoTracking()
            .Where(x => x.Id == planoId && x.TipoPessoa == TipoPessoa.Fisica)
            .Select(x => new { x.Valor })
            .SingleOrDefaultAsync(ct);
        if (plano is null || plano.Valor <= 0) return NotFound();
        try
        {
            return Ok(new { planoId, valorBase = plano.Valor,
                opcoes = AsaasParcelamentoPolicy.Simular(plano.Valor, config),
                versaoPolitica = config["Asaas:Parcelamento:VersaoPolitica"],
                apenasCotacao = true,
                emissaoParceladaDisponivel =
                    AsaasParcelamentoEmissaoPolicy.EscritaLiberada(config) &&
                    config.GetValue<bool>("Asaas:SandboxPublicCheckoutEnabled") &&
                    config.GetValue<bool>("Asaas:Parcelamento:PublicCheckoutSandboxEnabled") &&
                    !string.IsNullOrWhiteSpace(config["Asaas:Parcelamento:VersaoPolitica"]) &&
                    config["Asaas:Parcelamento:VersaoPolitica"]!.Length <= 80 });
        }
        catch (InvalidOperationException) { return StatusCode(503); }
    }

    [HttpPost("solicitacoes"), EnableRateLimiting("login"), RequestSizeLimit(16384)]
    public async Task<IActionResult> Criar(
        [FromHeader(Name = "X-Checkout-Token")] string? token,
        [FromBody] IntencaoVendaEntradaVm dados, CancellationToken ct)
    {
        if (!AmbienteDaSolicitacaoValido()) return NotFound();
        if (!AsaasCheckoutPublicoService.TokenValido(token)) return BadRequest();
        try { return Ok(await service.CriarAsync(token, dados, ct)); }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }

    [HttpGet("solicitacoes"), EnableRateLimiting("login")]
    public async Task<IActionResult> Consultar(
        [FromHeader(Name = "X-Checkout-Token")] string? token, CancellationToken ct)
    {
        if(!AmbienteDaSolicitacaoValido())return NotFound();
        var pedido = await service.ConsultarAsync(token, ct);
        return pedido is null ? NotFound() : Ok(pedido);
    }

    public sealed record EmissaoPedido(string Meio, int QuantidadeParcelas = 1,
        decimal? ValorTotalAceito = null, string? VersaoPoliticaAceita = null);

    [HttpPost("cobrancas"), EnableRateLimiting("login"), RequestSizeLimit(2048)]
    public async Task<IActionResult> Emitir(
        [FromHeader(Name = "X-Checkout-Token")] string? token,
        [FromBody] EmissaoPedido pedido, CancellationToken ct)
    {
        if (!AmbienteDaSolicitacaoValido()) return NotFound();
        if (!AsaasCheckoutPublicoService.TokenValido(token)) return NotFound();
        try
        {
            var resultado = await service.EmitirAsync(token, pedido.Meio, ct,
                pedido.QuantidadeParcelas, pedido.ValorTotalAceito,
                pedido.VersaoPoliticaAceita);
            return resultado is null ? NotFound() : Ok(resultado);
        }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }
}
