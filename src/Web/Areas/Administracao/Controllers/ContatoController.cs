using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Web.Models;
using Web.Services;
namespace PVHSAUDE.Web.Areas.Administracao.Controllers;
[Area("Administracao"), Authorize(Roles = "Administrador,Gestor,Comum"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ContatoController(ContatoApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try { return View(await api.ListarAsync(ct)); }
        catch (HttpRequestException) { ViewData["Erro"] = "Não foi possível carregar as mensagens."; return View(new List<ContatoVm>()); }
    }
    [HttpGet] public async Task<IActionResult> Detalhes(Guid id,CancellationToken ct){var c=await api.ObterAsync(id,ct);return c is null?NotFound():View(c);}
    [Authorize(Roles = "Administrador,Gestor"), HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> SuspenderNotificacao(Guid id,CancellationToken ct){try{await api.SuspenderNotificacaoAsync(id,ct);TempData["Sucesso"]="Notificação da mensagem suspensa.";}catch(HttpRequestException){TempData["Erro"]="Não foi possível suspender a notificação.";}return RedirectToAction(nameof(Index));}
    [Authorize(Roles = "Administrador"), HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> Excluir(Guid id,CancellationToken ct){try{await api.ExcluirAsync(id,ct);TempData["Sucesso"]="Mensagem excluída.";}catch(HttpRequestException){TempData["Erro"]="Não foi possível excluir a mensagem.";}return RedirectToAction(nameof(Index));}
}
