using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/credenciados")]
public class CredenciadosController(ICredenciadoService service) : ServiceController
{
    [HttpGet] public Task<IActionResult> Listar(CancellationToken ct) => Executar(async () => Ok(await service.ListarAsync(ct)));
    [HttpGet("{id:guid}")] public Task<IActionResult> Obter(Guid id, CancellationToken ct) => Executar(async () => Ok(await service.ObterAsync(id, ct)));
    [Authorize(Roles = "Administrador,Gestor"), HttpPost] public Task<IActionResult> Criar(CredenciadoEntradaVm vm, CancellationToken ct) => Executar(async () =>
    { var p = await service.CriarAsync(vm, ct); return CreatedAtAction(nameof(Obter), new { id = p.Id }, p); });
    [Authorize(Roles = "Administrador,Gestor"), HttpPut("{id:guid}")] public Task<IActionResult> Atualizar(Guid id, CredenciadoEntradaVm vm, CancellationToken ct) => Executar(async () =>
    { await service.AtualizarAsync(id, vm, ct); return NoContent(); });
    [Authorize(Roles = "Administrador"), HttpDelete("{id:guid}")] public Task<IActionResult> Excluir(Guid id, CancellationToken ct) => Executar(async () =>
    { await service.ExcluirAsync(id, ct); return NoContent(); });
    [Authorize(Roles = "Administrador,Gestor"), HttpPost("{id:guid}/imagem"), RequestSizeLimit(5_242_880)]
    public Task<IActionResult> UploadImagem(Guid id, IFormFile imagem, CancellationToken ct) => Executar(async () =>
    {
        await using var stream = imagem.OpenReadStream();
        return Ok(new { ImagemUrl = await service.UploadImagemAsync(id, imagem.FileName, imagem.Length, stream, ct) });
    });
    [Authorize(Roles = "Administrador,Gestor"), HttpDelete("{id:guid}/imagens")]
    public Task<IActionResult> RemoverImagem(Guid id, [FromQuery] string url, CancellationToken ct) => Executar(async () =>
    { await service.RemoverImagemAsync(id, url, ct); return NoContent(); });
}
