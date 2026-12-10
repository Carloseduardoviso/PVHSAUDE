using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/menus-credenciamento")]
public sealed class MenusCredenciamentoController(IMenuCredenciamentoService service) : ServiceController
{
    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] bool somenteAtivos, CancellationToken ct) => Executar(async () => Ok(await service.ListarAsync(somenteAtivos, ct)));

    [Authorize(Roles = "Administrador,Gestor"), HttpPost]
    public Task<IActionResult> Criar(MenuCredenciamentoVm vm, CancellationToken ct) => Executar(async () =>
    {
        var item = await service.CriarAsync(vm, ct);
        return Created($"api/menus-credenciamento/{item.Id}", item);
    });

    [Authorize(Roles = "Administrador,Gestor"), HttpPut("{id:guid}")]
    public Task<IActionResult> Atualizar(Guid id, MenuCredenciamentoVm vm, CancellationToken ct) => Executar(async () => Ok(await service.AtualizarAsync(id, vm, ct)));
}
