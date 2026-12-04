using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/contatos")]
public class ContatosController(IContatoService service) : ServiceController
{
    [HttpGet, Authorize(Roles = "Administrador,Gestor,Comum"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] public Task<IActionResult> Listar(CancellationToken ct) => Executar(async () => Ok(await service.ListarAsync(ct)));
    [HttpGet("{id:guid}"), Authorize(Roles = "Administrador,Gestor,Comum"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] public Task<IActionResult> Obter(Guid id, CancellationToken ct) => Executar(async () => Ok(await service.ObterAsync(id, ct)));
    [HttpPatch("{id:guid}/suspender-notificacao"), Authorize(Roles = "Administrador,Gestor")] public Task<IActionResult> SuspenderNotificacao(Guid id, CancellationToken ct) => Executar(async () =>
    { await service.SuspenderNotificacaoAsync(id, ct); return NoContent(); });
    [HttpDelete("{id:guid}"), Authorize(Roles = "Administrador")] public Task<IActionResult> Excluir(Guid id, CancellationToken ct) => Executar(async () =>
    { await service.ExcluirAsync(id, ct); return NoContent(); });
    [HttpPost, AllowAnonymous, EnableRateLimiting("login"), RequestSizeLimit(65536)] public Task<IActionResult> Criar(ContatoEntradaVm vm, CancellationToken ct) => Executar(async () =>
    { await service.CriarAsync(vm, ct); return Ok(); });
}
