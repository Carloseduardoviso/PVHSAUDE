using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/beneficiarios"), Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class BeneficiariosController(IBeneficiarioService service) : ServiceController
{
    private bool PodeConsultar() => User.Identity?.IsAuthenticated == true &&
        (User.IsInRole(nameof(Role.Administrador)) || User.IsInRole(nameof(Role.Gestor)) || User.IsInRole(nameof(Role.Comum))) &&
        AcessoMenu.PodeAcessar(User, "Beneficiario");

    private bool PodeGerenciar() => PodeConsultar() &&
        (User.IsInRole(nameof(Role.Administrador)) || User.IsInRole(nameof(Role.Gestor)));

    private bool PodeExcluir() => PodeConsultar() && User.IsInRole(nameof(Role.Administrador));

    [HttpGet]
    public Task<IActionResult> Listar(CancellationToken ct) =>
        !PodeConsultar() ? Task.FromResult<IActionResult>(Forbid()) :
        Executar(async () => Ok(await service.ListarAsync(ct)));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct) =>
        !PodeConsultar() ? Task.FromResult<IActionResult>(Forbid()) :
        Executar(async () => Ok(await service.ObterAsync(id, ct)));

    [HttpPost]
    public Task<IActionResult> Criar(BeneficiarioEntradaVm vm, CancellationToken ct) =>
        !PodeGerenciar() ? Task.FromResult<IActionResult>(Forbid()) :
        Executar(async () => { var p = await service.CriarAsync(vm, ct); return CreatedAtAction(nameof(Obter), new { id = p.Id }, p); });

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Atualizar(Guid id, BeneficiarioEntradaVm vm, CancellationToken ct) =>
        !PodeGerenciar() ? Task.FromResult<IActionResult>(Forbid()) :
        Executar(async () => { await service.AtualizarAsync(id, vm, ct); return NoContent(); });

    [HttpPost("{id:guid}/inativar")]
    public Task<IActionResult> Inativar(Guid id, CancellationToken ct) =>
        !PodeGerenciar() ? Task.FromResult<IActionResult>(Forbid()) :
        Executar(async () => { await service.InativarAsync(id, ct); return NoContent(); });

    [HttpDelete("{id:guid}")]
    public Task<IActionResult> Excluir(Guid id, CancellationToken ct) =>
        !PodeExcluir() ? Task.FromResult<IActionResult>(Forbid()) :
        Executar(async () => { await service.ExcluirAsync(id, ct); return NoContent(); });
}
