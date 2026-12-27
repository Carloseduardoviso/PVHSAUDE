using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using Web.Services;

namespace PVHSAUDE.Web.Areas.Beneficiario.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Area("Beneficiario"), Authorize(AuthenticationSchemes = BeneficiarioAuthentication.Scheme, Roles = "Beneficiario")]
public class MinhaAreaController(AcessoBeneficiarioApiClient acessos,IConfiguration? config=null) : Controller
{
    private string? AmbienteCheckout => config?["Asaas:Environment"]=="Sandbox"?"Sandbox":
        config?["Asaas:Environment"]=="Production"&&string.Equals(config?["Asaas:Production:RuntimeEnabled"],"true",StringComparison.OrdinalIgnoreCase)
            ?"Production":null;
    private bool CheckoutGate(string tipo) => AmbienteCheckout=="Sandbox" ||
        (AmbienteCheckout=="Production"&&string.Equals(config?["Asaas:Production:Operational"+tipo+"Enabled"],"true",StringComparison.OrdinalIgnoreCase));

    public Task<IActionResult> Index(CancellationToken ct) => Pagina(nameof(Index), ct);
    public Task<IActionResult> Dados(CancellationToken ct) => Pagina(nameof(Dados), ct);
    public Task<IActionResult> Plano(CancellationToken ct) => Pagina(nameof(Plano), ct);
    public async Task<IActionResult> Pagamentos(CancellationToken ct)
    {
        var pagina = await Pagina(nameof(Pagamentos), ct);
        if (pagina is not ViewResult resultado || resultado.Model is not AreaBeneficiarioVm) return pagina;
        try
        {
            ViewBag.Financeiro = await acessos.FinanceiroAsync(ct);
            ViewBag.CheckoutAmbiente=AmbienteCheckout;
            return resultado;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(HttpContext, BeneficiarioAuthentication.Scheme);
            return RedirectToAction("Login", "BeneficiarioConta", new { sessaoEncerrada = true });
        }
        catch (HttpRequestException) { ViewBag.ErroFinanceiro = "Historico indisponivel no momento."; return resultado; }
    }
    [HttpGet]
    public async Task<IActionResult> CheckoutMensalidade(Guid mensalidadeId, CancellationToken ct)
    {
        if (mensalidadeId == Guid.Empty||!CheckoutGate("MensalidadeCheckout")) return NotFound();
        try
        {
            var resumo = await acessos.CheckoutMensalidadeAsync(mensalidadeId, ct);
            return resumo is null||!AsaasCheckoutUiPolicy.MesmoAmbiente(AmbienteCheckout,resumo.AmbienteAsaas) ? NotFound() : View(resumo);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { return NotFound(); }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckoutMensalidade(Guid mensalidadeId, string meio, bool confirmar, CancellationToken ct,string? ambienteAsaas=null)
    {
        if (!CheckoutGate("MensalidadeCheckout")||!AsaasCheckoutUiPolicy.MesmoAmbiente(AmbienteCheckout,ambienteAsaas))return NotFound();
        if (mensalidadeId == Guid.Empty || !confirmar || meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            return BadRequest();
        try
        {
            var resultado = await acessos.ConfirmarCheckoutMensalidadeAsync(mensalidadeId, meio, ct,ambienteAsaas);
            if(resultado is null||!AsaasCheckoutUiPolicy.MesmoAmbiente(AmbienteCheckout,resultado.AmbienteAsaas))return NotFound();
            TempData["CheckoutMensalidadeAviso"] = "Solicitacao encaminhada. Consulte a segunda via quando o vinculo Asaas estiver confirmado.";
            return RedirectToAction(nameof(Pagamentos));
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { return NotFound(); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict)
        { TempData["CheckoutMensalidadeAviso"] = "Cobranca indisponivel ou ja reservada. Consulte a segunda via e a conciliacao."; return RedirectToAction(nameof(Pagamentos)); }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    [HttpGet]
    public async Task<IActionResult> SegundaVia(Guid mensalidadeId, CancellationToken ct)
    {
        if (mensalidadeId == Guid.Empty||!CheckoutGate("SecondVia")) return NotFound();
        try
        {
            var resultado = await acessos.SegundaViaAsaasAsync(mensalidadeId, ct);
            if(resultado is null||!AsaasCheckoutUiPolicy.MesmoAmbiente(AmbienteCheckout,resultado.AmbienteAsaas))return NotFound();
            var url=AsaasCheckoutUiPolicy.UrlSegura(AmbienteCheckout,resultado.AmbienteAsaas,resultado.UrlPagamento,resultado.Meio);
            return View(resultado with {UrlPagamento=url,PixCopiaCola=url is not null&&AmbienteCheckout=="Sandbox"?resultado.PixCopiaCola:null,
                PixQrCodeBase64=url is not null&&AmbienteCheckout=="Sandbox"?resultado.PixQrCodeBase64:null,LinhaDigitavel=url is not null&&AmbienteCheckout=="Sandbox"?resultado.LinhaDigitavel:null});
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return NotFound();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(HttpContext, BeneficiarioAuthentication.Scheme);
            return RedirectToAction("Login", "BeneficiarioConta", new { sessaoEncerrada = true });
        }
        catch (HttpRequestException) { return View("Indisponivel"); }
    }

    public Task<IActionResult> Dependentes(CancellationToken ct) => Pagina(nameof(Dependentes), ct);
    public Task<IActionResult> Carteirinha(CancellationToken ct) => Pagina(nameof(Carteirinha), ct);

    [HttpGet]
    public IActionResult AlterarSenha() => View(new PVHSAUDE.Web.Areas.Beneficiario.Models.AlteracaoSenhaBeneficiarioContaVm());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AlterarSenha(PVHSAUDE.Web.Areas.Beneficiario.Models.AlteracaoSenhaBeneficiarioContaVm model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (!await acessos.AlterarSenhaAsync(model.SenhaAtual, model.NovaSenha, ct))
            {
                ModelState.AddModelError("", "Confira a senha atual e escolha uma nova senha diferente.");
                return View(model);
            }
            await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(HttpContext, BeneficiarioAuthentication.Scheme);
            TempData["CadastroConcluido"] = "Senha alterada com sucesso. Entre novamente com sua nova senha.";
            return RedirectToAction("Login", "BeneficiarioConta");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(HttpContext, BeneficiarioAuthentication.Scheme);
            return RedirectToAction("Login", "BeneficiarioConta", new { sessaoEncerrada = true });
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError("", "Não foi possível alterar a senha agora. Tente novamente.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            ModelState.AddModelError("", "A operação demorou a responder. Tente novamente.");
        }
        return View(model);
    }

    private async Task<IActionResult> Pagina(string view, CancellationToken ct)
    {
        try
        {
            AreaBeneficiarioVm? model = await acessos.MinhaAreaAsync(ct);
            if (view == nameof(Dependentes) && model?.EhDependente == true)
                return RedirectToAction(nameof(Index));
            if (model is null) return NotFound();
            if (view == nameof(Carteirinha) &&
                model.AptaAtendimento == true)
            {
                try
                {
                    var token = await acessos.TokenCarteirinhaAsync(ct);
                    using var data = QRCoder.QRCodeGenerator.GenerateQrCode(token, QRCoder.QRCodeGenerator.ECCLevel.M);
                    using var qr = new QRCoder.PngByteQRCode(data);
                    ViewData["CarteirinhaQr"] = Convert.ToBase64String(qr.GetGraphic(5));
                }
                catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden)
                {
                    model = await acessos.MinhaAreaAsync(ct);
                    if (model is null) return NotFound();
                }
            }
            return View(view, model);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(HttpContext, BeneficiarioAuthentication.Scheme);
            return RedirectToAction("Login", "BeneficiarioConta", new { sessaoEncerrada = true, returnUrl = Request.Path.ToString() + Request.QueryString.ToString() });
        }
        catch (HttpRequestException)
        {
            return View("Indisponivel");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return View("Indisponivel");
        }
    }
}
