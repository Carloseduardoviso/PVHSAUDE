using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/credenciados")]
public class CredenciadosController(ICredenciadoService service) : ServiceController
{
    private bool PodeConsultarDadosInternos() =>
        User.Identity?.IsAuthenticated == true &&
        (User.IsInRole("Administrador") || User.IsInRole("Gestor") || User.IsInRole("Comum")) &&
        AcessoMenu.PodeAcessar(User, "Credenciado");

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> Listar(CancellationToken ct) => Executar(async () =>
    {
        var registros = await service.ListarAsync(ct);
        if (PodeConsultarDadosInternos()) return Ok(registros);
        return Ok(registros.Where(x => x.StatusCredenciamento == PVHSAUDE.Domain.Enuns.StatusCredenciamento.Ativo)
            .Select(x => x with { Observacoes = null }).ToList());
    });
    [HttpGet("{id:guid}"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct) => Executar(async () =>
    {
        var registro = await service.ObterAsync(id, ct);
        if (PodeConsultarDadosInternos()) return Ok(registro);
        if (registro.StatusCredenciamento != PVHSAUDE.Domain.Enuns.StatusCredenciamento.Ativo) return NotFound();
        return Ok(registro with { Observacoes = null });
    });
    [Authorize(Roles = "Administrador,Gestor"), HttpPost] public Task<IActionResult> Criar(CredenciadoEntradaVm vm, CancellationToken ct) => Executar(async () =>
    { var p = await service.CriarAsync(vm, ct); return CreatedAtAction(nameof(Obter), new { id = p.Id }, p); });
    [Authorize(Roles = "Administrador,Gestor"), HttpPut("{id:guid}")] public Task<IActionResult> Atualizar(Guid id, CredenciadoEntradaVm vm, CancellationToken ct) => Executar(async () =>
    { await service.AtualizarAsync(id, vm, ct); return NoContent(); });
    [Authorize(Roles = "Administrador"), HttpDelete("{id:guid}")] public Task<IActionResult> Excluir(Guid id, CancellationToken ct) => Executar(async () =>
    { await service.ExcluirAsync(id, ct); return NoContent(); });
    [Authorize(Roles = "Administrador,Gestor"), HttpPost("{id:guid}/imagem"), RequestSizeLimit(6_291_456)]
    public Task<IActionResult> UploadImagem(Guid id, IFormFile imagem, CancellationToken ct) => Executar(async () =>
    {
        await using var stream = imagem.OpenReadStream();
        return Ok(new { ImagemUrl = await service.UploadImagemAsync(id, imagem.FileName, imagem.Length, stream, ct) });
    });
    [Authorize(Roles = "Administrador,Gestor"), HttpDelete("{id:guid}/imagens")]
    public Task<IActionResult> RemoverImagem(Guid id, [FromQuery] string url, CancellationToken ct) => Executar(async () =>
    { await service.RemoverImagemAsync(id, url, ct); return NoContent(); });
}
