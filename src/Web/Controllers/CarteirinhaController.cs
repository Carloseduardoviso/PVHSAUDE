using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Web.Models;
using Web.Services;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Web.Controllers;

public class CarteirinhaController(PlanoApiClient planos, IntencaoVendaApiClient intencoes, IConfiguration config) : Controller
{
    private bool CheckoutSandboxHabilitado =>
        config.GetValue<bool>("Asaas:SandboxPublicCheckoutEnabled") &&
        string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal);

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        // A UI so oferece emissao quando a API confirma todos os gates (incluindo credencial).
        // Nenhuma configuracao sensivel e enviada ao navegador.
        ViewBag.CheckoutSandboxHabilitado = false;
        if (CheckoutSandboxHabilitado)
        {
            try { ViewBag.CheckoutSandboxHabilitado = await intencoes.CheckoutDisponivelAsync(cancellationToken); }
            catch (HttpRequestException) { /* Falha fechada: nao oferecer emissao indisponivel. */ }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            { /* Falha fechada em timeout. */ }
        }
        try
        {
            ViewBag.Planos = (await planos.ListarAsync(cancellationToken))
                .Where(x => x.TipoPessoa == TipoPessoa.Fisica).ToList();
        }
        catch (HttpRequestException)
        {
            ViewBag.Planos = Array.Empty<PlanoVm>();
            ViewData["PlanosErro"] = "Não foi possível carregar os planos. Tente novamente em instantes.";
        }
        return View();
    }

    // Fluxo administrativo legado: não usado pelo formulário público de checkout.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CriarIntencao([FromBody] IntencaoVendaEntradaVm vm, CancellationToken ct)
    {
        try { await intencoes.CriarAsync(vm, ct); return Ok(); }
        catch (HttpRequestException) { return StatusCode(503, new { message = "Não foi possível registrar a solicitação." }); }
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("checkout-publico")]
    [RequestSizeLimit(16384), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> CriarCheckout(
        [FromHeader(Name = "X-Checkout-Token")] string? token,
        [FromBody] IntencaoVendaEntradaVm pedido, CancellationToken ct)
    {
        if (!CheckoutSandboxHabilitado) return NotFound();
        try { return Ok(await intencoes.CriarCheckoutAsync(token ?? "", pedido, ct)); }
        catch (HttpRequestException ex) { return ErroApi(ex); }
    }

    [HttpGet, EnableRateLimiting("checkout-publico")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ConsultarCheckout(
        [FromHeader(Name = "X-Checkout-Token")] string? token, CancellationToken ct)
    {
        if (!CheckoutSandboxHabilitado) return NotFound();
        try { return Ok(await intencoes.ConsultarCheckoutAsync(token ?? "", ct)); }
        catch (HttpRequestException ex) { return ErroApi(ex); }
    }

    // Previa informativa. Nao emite nem reserva parcelas e nao habilita cobrancas.
    [HttpGet, EnableRateLimiting("checkout-publico")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> CotarParcelamento(Guid planoId, CancellationToken ct)
    {
        if (!CheckoutSandboxHabilitado || planoId == Guid.Empty) return NotFound();
        try
        {
            var cotacao = await intencoes.CotarParcelamentoAsync(planoId, ct);
            return cotacao is null ? NotFound() : Ok(cotacao);
        }
        catch (HttpRequestException ex) { return ErroApi(ex); }
    }

    public sealed record MeioCheckout(string Meio, int QuantidadeParcelas = 1,
        decimal? ValorTotalAceito = null, string? VersaoPoliticaAceita = null);

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("checkout-publico")]
    [RequestSizeLimit(2048), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> EmitirCheckout(
        [FromHeader(Name = "X-Checkout-Token")] string? token,
        [FromBody] MeioCheckout pedido, CancellationToken ct)
    {
        if (!CheckoutSandboxHabilitado) return NotFound();
        try { return Ok(await intencoes.EmitirCheckoutAsync(token ?? "",
            pedido.Meio, ct, pedido.QuantidadeParcelas, pedido.ValorTotalAceito,
            pedido.VersaoPoliticaAceita)); }
        catch (HttpRequestException ex) { return ErroApi(ex); }
    }

    private IActionResult ErroApi(HttpRequestException ex) => ex.StatusCode switch
    {
        HttpStatusCode.BadRequest => BadRequest(),
        HttpStatusCode.NotFound => NotFound(),
        HttpStatusCode.Conflict => Conflict(new { message = "Pedido já existente ou aguardando conciliação." }),
        HttpStatusCode.TooManyRequests => StatusCode(429),
        _ => StatusCode(503, new { message = "Checkout indisponível no momento." })
    };
}
