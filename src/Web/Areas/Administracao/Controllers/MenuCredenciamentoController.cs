using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using Web.Services;

namespace PVHSAUDE.Web.Areas.Administracao.Controllers;

[Area("Administracao")]
public sealed class MenuCredenciamentoController(MenuCredenciamentoApiClient menus) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try { return View(await menus.ListarAsync(false, ct)); }
        catch (HttpRequestException) { TempData["Error"] = "Não foi possível carregar os menus."; return View(Array.Empty<MenuCredenciamentoRespostaVm>()); }
    }

    [Authorize(Roles = "Administrador,Gestor"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(MenuCredenciamentoVm model, CancellationToken ct)
    {
        try
        {
            if (model.Id == Guid.Empty) await menus.CriarAsync(model, ct); else await menus.AtualizarAsync(model, ct);
            TempData["Success"] = "Menu salvo com sucesso.";
        }
        catch (HttpRequestException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }
}
