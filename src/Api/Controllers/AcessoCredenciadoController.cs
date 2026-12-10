using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Application.AppService;

namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/acesso-credenciado"), Authorize(Roles = "Administrador")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AcessoCredenciadoController(GestaoAcessoCredenciadoService gestao) : ServiceController
{
    [HttpGet("contas/{credenciadoId:guid}")]
    public Task<IActionResult> Listar(Guid credenciadoId, CancellationToken ct) => Executar(async () => Ok(await gestao.ListarAsync(credenciadoId, ct)));

    [HttpPost("contas"), EnableRateLimiting("login")]
    public Task<IActionResult> Criar(CriarContaCredenciadoVm model, CancellationToken ct) =>
        Executar(async () =>
        {
            var id = await gestao.CriarAsync(model.CredenciadoId, model.Nome, model.Email, model.Senha, ct);
            HttpContext.Items["Auditoria.AlvoId"] = id;
            HttpContext.Items["Auditoria.CredenciadoId"] = model.CredenciadoId;
            return Ok(new { UsuarioId = id });
        });

    [HttpPost("contas/{usuarioId:guid}/ativar")]
    public Task<IActionResult> Ativar(Guid usuarioId, CancellationToken ct) =>
        Executar(async () =>
        {
            var estabelecimento = await gestao.DefinirAtivoAsync(usuarioId, true, ct);
            if (estabelecimento is Guid id) HttpContext.Items["Auditoria.CredenciadoId"] = id;
            return NoContent();
        });

    [HttpPost("contas/{usuarioId:guid}/bloquear")]
    public Task<IActionResult> Bloquear(Guid usuarioId, CancellationToken ct) =>
        Executar(async () =>
        {
            var estabelecimento = await gestao.DefinirAtivoAsync(usuarioId, false, ct);
            if (estabelecimento is Guid id) HttpContext.Items["Auditoria.CredenciadoId"] = id;
            return NoContent();
        });
}

public sealed class CriarContaCredenciadoVm
{
    public Guid CredenciadoId { get; set; }
    [Required, StringLength(200)] public string Nome { get; set; } = "";
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 12)] public string Senha { get; set; } = "";
}
