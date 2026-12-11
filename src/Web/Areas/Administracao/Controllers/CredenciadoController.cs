using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Web.Models;
using Web.Services;

namespace PVHSAUDE.Web.Areas.Administracao.Controllers;

[Area("Administracao")]
public class CredenciadoController(CredenciadoApiClient credenciados, DescontoApiClient descontos, PlanoApiClient planos, MenuCredenciamentoApiClient menus, AcessoCredenciadoApiClient acessos) : Controller
{
    public async Task<IActionResult> Index(string? nomeFantasia, DateTime? dataCadastro, CancellationToken ct)
    {
        try
        {
            var model = await credenciados.ListarAsync(ct);
            if (!string.IsNullOrWhiteSpace(nomeFantasia)) model = model.Where(x => x.NomeFantasia.Contains(nomeFantasia.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (dataCadastro.HasValue) model = model.Where(x => x.DataCadastro.ToLocalTime().Date == dataCadastro.Value.Date).ToList();
            ViewBag.NomeFantasia = nomeFantasia;
            ViewBag.DataCadastro = dataCadastro?.ToString("yyyy-MM-dd");
            return View(model);
        }
        catch (HttpRequestException) { ViewData["Error"] = "Não foi possível carregar os credenciados."; return View(Array.Empty<CredenciadoVm>()); }
    }
    private async Task Catalogos(CancellationToken ct)
    {
        ViewBag.Descontos = (await descontos.ListarAsync(ct)).Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(x.Nome, x.Id.ToString())).ToList();
        ViewBag.Planos = (await planos.ListarAsync(ct)).Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(x.Nome + " - " + x.Valor.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")), x.Id.ToString())).ToList();
        ViewBag.Especialidades = await credenciados.EspecialidadesAsync(ct);
        ViewBag.Procedimentos = await credenciados.ProcedimentosAsync(ct);
        var arvore = await menus.ListarAsync(true, ct);
        ViewBag.MenusCredenciamento = OpcoesMenus(arvore).ToList();
    }
    public static IEnumerable<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> OpcoesMenus(
        IEnumerable<PVHSAUDE.Application.ViewModels.MenuCredenciamentoRespostaVm> arvore, string prefixo = "")
    {
        foreach (var item in arvore)
        {
            if (!item.Ativo) continue;
            var caminho = prefixo + item.Nome;
            yield return new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(caminho, item.Id.ToString());
            foreach (var filho in OpcoesMenus(item.Submenus ?? [], caminho + " / "))
                yield return filho;
        }
    }
    [Authorize(Roles = "Administrador,Gestor")]
    public async Task<IActionResult> Create(CancellationToken ct) { await Catalogos(ct); return View(new CredenciadoVm()); }
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) { var model = await credenciados.ObterAsync(id, ct); await Catalogos(ct); if (model is null) return NotFound(); ViewBag.Acessos = await acessos.ListarAsync(id, ct); return View(model); }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrador,Gestor")]
    public async Task<IActionResult> CriarAcesso(Guid id, string nome, string email, string senha, CancellationToken ct)
    {
        try
        {
            await acessos.CriarAsync(new CriarContaCredenciadoWebVm(id, nome, email, senha), ct);
            TempData["Success"] = "Acesso do credenciado criado e aguardando ativação.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (HttpRequestException) { TempData["Error"] = "Não foi possível criar o acesso do credenciado."; }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrador,Gestor")]
    public async Task<IActionResult> AlterarAcesso(Guid id, Guid usuarioId, bool ativo, CancellationToken ct)
    {
        try { await acessos.AlterarStatusAsync(usuarioId, ativo, ct); TempData["Success"] = ativo ? "Acesso ativado." : "Acesso bloqueado."; }
        catch (HttpRequestException) { TempData["Error"] = "Não foi possível alterar o acesso."; }
        return RedirectToAction(nameof(Details), new { id });
    }
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = "Administrador,Gestor")]
    public async Task<IActionResult> Create(CredenciadoVm model, CancellationToken ct) { model.Id = Guid.Empty; await Catalogos(ct); if (!ModelState.IsValid) return View(model); try { await credenciados.SalvarAsync(model, ct); await EnviarImagem(model, ct); } catch (HttpRequestException ex) { ModelState.AddModelError("", ex.Message); return View(model); } TempData["Success"] = "Credenciamento cadastrado com sucesso."; return RedirectToAction(nameof(Index)); }
    [Authorize(Roles = "Administrador,Gestor")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct) { var model = await credenciados.ObterAsync(id, ct); await Catalogos(ct); return model is null ? NotFound() : View(model); }
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = "Administrador,Gestor")]
    public async Task<IActionResult> Edit(CredenciadoVm model, CancellationToken ct) { if (model.Id == Guid.Empty) return BadRequest(); await Catalogos(ct); if (!ModelState.IsValid) return View(model); try { await credenciados.SalvarAsync(model, ct); await EnviarImagem(model, ct); } catch (HttpRequestException ex) { ModelState.AddModelError("", ex.Message); return View(model); } TempData["Success"] = "Credenciamento atualizado com sucesso."; return RedirectToAction(nameof(Index)); }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty) return BadRequest();
        try { await credenciados.ExcluirAsync(id, ct); TempData["Success"] = "Credenciamento excluído com sucesso."; }
        catch (HttpRequestException ex)
        {
            TempData["Error"] = ex.StatusCode switch
            {
                System.Net.HttpStatusCode.Conflict => "Este credenciamento possui beneficiários vinculados e não pode ser excluído.",
                System.Net.HttpStatusCode.NotFound => "Credenciamento não encontrado.",
                _ => "Não foi possível excluir o credenciamento. Tente novamente."
            };
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = "Administrador,Gestor")]
    public async Task<IActionResult> RemoverImagem(Guid id, string url, CancellationToken ct)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(url)) return BadRequest();
        try { await credenciados.RemoverImagemAsync(id, url, ct); TempData["Success"] = "Imagem removida com sucesso."; }
        catch (HttpRequestException ex) { TempData["Error"] = ex.StatusCode == System.Net.HttpStatusCode.NotFound ? "Imagem não encontrada." : "Não foi possível remover a imagem."; }
        return RedirectToAction(nameof(Edit), new { id });
    }

    private async Task EnviarImagem(CredenciadoVm model, CancellationToken ct)
    {
        if (model.Imagens.Count == 0 && model.Imagem is not null) model.Imagens = [model.Imagem];
        if (model.Imagens.Count == 0) return;
        var id = model.Id;
        if (id == Guid.Empty)
        {
            var cnpj = new string(model.Cnpj.Where(char.IsDigit).ToArray());
            id = (await credenciados.ListarAsync(ct)).FirstOrDefault(x => x.Cnpj == cnpj)?.Id ?? Guid.Empty;
        }
        if (id != Guid.Empty)
            foreach (var imagem in model.Imagens) await credenciados.UploadImagemAsync(id, imagem, ct);
    }
}
