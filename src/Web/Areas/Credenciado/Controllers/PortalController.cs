using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using Web.Services;

namespace PVHSAUDE.Web.Areas.Credenciado.Controllers;
[Area("Credenciado"), Authorize(AuthenticationSchemes = "Credenciado", Roles = "Credenciado")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PortalController(PortalCredenciadoApiClient api) : Controller
{
    [HttpGet, AllowAnonymous]
    public IActionResult Login() => View(new LoginVm());

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            var token = await api.LoginAsync(model, ct);
            if (!string.IsNullOrWhiteSpace(token))
            {
                var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Credenciado")], "Credenciado");
                var properties = new AuthenticationProperties { IsPersistent = false };
                properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = token }]);
                await HttpContext.SignInAsync("Credenciado", new ClaimsPrincipal(identity), properties);
                return RedirectToAction(nameof(Index));
            }
            ModelState.AddModelError("", "E-mail ou senha inválidos, ou acesso indisponível.");
        }
        catch (HttpRequestException) { ModelState.AddModelError("", "Não foi possível entrar. Tente novamente mais tarde."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { ModelState.AddModelError("", "Serviço temporariamente indisponível."); }
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try { if (await api.SessaoAsync(ct)) return View(); }
        catch (HttpRequestException) { ViewData["Resultado"] = "INDISPONIVEL"; return View(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { ViewData["Resultado"] = "INDISPONIVEL"; return View(); }
        await HttpContext.SignOutAsync("Credenciado");
        return RedirectToAction(nameof(Login));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Validar(string? token, CancellationToken ct)
    {
        try
        {
            if (!await api.SessaoAsync(ct))
            {
                await HttpContext.SignOutAsync("Credenciado");
                return RedirectToAction(nameof(Login));
            }
            ViewData["Resultado"] = string.IsNullOrWhiteSpace(token) || token.Length > 4096
                ? "CODIGO_INVALIDO" : await api.ValidarAsync(token.Trim(), ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        {
            await HttpContext.SignOutAsync("Credenciado");
            return RedirectToAction(nameof(Login));
        }
        catch (HttpRequestException) { ViewData["Resultado"] = "INDISPONIVEL"; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { ViewData["Resultado"] = "INDISPONIVEL"; }
        return View(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sair()
    {
        await HttpContext.SignOutAsync("Credenciado");
        return RedirectToAction(nameof(Login));
    }
}
