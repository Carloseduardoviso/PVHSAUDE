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
        config["Asaas:Environment"]=="Sandbox";
    private string? AmbienteCheckoutConfigurado => CheckoutSandboxHabilitado?"Sandbox":
        config["Asaas:Environment"]=="Production" &&
        string.Equals(config["Asaas:Production:RuntimeEnabled"],"true",StringComparison.OrdinalIgnoreCase)&&
        string.Equals(config["Asaas:Production:OperationalPublicCheckoutEnabled"],"true",StringComparison.OrdinalIgnoreCase)
            ?"Production":null;
    private async Task<string?> AutorizadoAsync(CancellationToken ct)
    {
        var ambiente=AmbienteCheckoutConfigurado;
        var h=Request.Headers["X-Checkout-Environment"];
        if(ambiente is null||h.Count!=1||h[0]!=ambiente)return null;
        return await intencoes.CheckoutDisponivelAsync(ct,ambiente)?ambiente:null;
    }
    private IActionResult Situacao(IntencaoVendaApiClient.CheckoutSituacao resultado,string ambiente)
    {
        if(!AsaasCheckoutUiPolicy.MesmoAmbiente(ambiente,resultado.AmbienteAsaas))return NotFound();
        var url=AsaasCheckoutUiPolicy.UrlSegura(ambiente,resultado.AmbienteAsaas,resultado.UrlPagamento,resultado.Meio);
        return Ok(resultado with {UrlPagamento=url,Meio=url is null?null:resultado.Meio,
            PixCopiaCola=ambiente=="Sandbox"&&url is not null?resultado.PixCopiaCola:null,
            PixQrCodeBase64=ambiente=="Sandbox"&&url is not null?resultado.PixQrCodeBase64:null,
            LinhaDigitavel=ambiente=="Sandbox"&&url is not null?resultado.LinhaDigitavel:null});
    }
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        // A UI so oferece emissao quando a API confirma todos os gates (incluindo credencial).
        // Nenhuma configuracao sensivel e enviada ao navegador.
        ViewBag.CheckoutAmbiente = null;
        if (AmbienteCheckoutConfigurado is string ambiente)
        {
            try { if(await intencoes.CheckoutDisponivelAsync(cancellationToken,ambiente))ViewBag.CheckoutAmbiente=ambiente; }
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
        try
        {
            var ambiente=await AutorizadoAsync(ct);if(ambiente is null)return NotFound();
            return Ok(await intencoes.CriarCheckoutAsync(token??"",pedido,ct,ambiente));
        }
        catch (HttpRequestException ex) { return ErroApi(ex); }
    }

    [HttpGet, EnableRateLimiting("checkout-publico")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ConsultarCheckout(
        [FromHeader(Name = "X-Checkout-Token")] string? token, CancellationToken ct)
    {
        try
        {
            var ambiente=await AutorizadoAsync(ct);if(ambiente is null)return NotFound();
            return Situacao(await intencoes.ConsultarCheckoutAsync(token??"",ct,ambiente),ambiente);
        }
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
        try
        {
            var ambiente=await AutorizadoAsync(ct);if(ambiente is null)return NotFound();
            if(ambiente=="Production"&&(pedido.QuantidadeParcelas!=1||pedido.ValorTotalAceito.HasValue))return BadRequest();
            return Situacao(await intencoes.EmitirCheckoutAsync(token??"",pedido.Meio,ct,pedido.QuantidadeParcelas,
                pedido.ValorTotalAceito,pedido.VersaoPoliticaAceita,ambiente),ambiente);
        }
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
