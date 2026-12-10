using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using Web.Services;

namespace Web.ViewComponents;

public sealed class MenuCredenciamentoViewComponent(MenuCredenciamentoApiClient menus) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(CancellationToken ct)
    {
        try { return View(await menus.ListarAsync(true, ct)); }
        catch (HttpRequestException) { return View(Array.Empty<MenuCredenciamentoRespostaVm>()); }
    }
}
