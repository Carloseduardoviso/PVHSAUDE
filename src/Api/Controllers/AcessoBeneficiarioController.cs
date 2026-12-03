using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/acesso-beneficiario")]
public class AcessoBeneficiarioController(IPortalAcessoService service, IConfirmacaoAcessoBeneficiario? confirmacao = null, IRecuperacaoSenhaBeneficiario? recuperacao = null, IAlteracaoSenhaBeneficiario? alteracao = null) : ServiceController
{
    [HttpPost("cadastro"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> Cadastro(CadastroAcessoBeneficiarioVm model, CancellationToken ct) =>
        Executar(async () =>
        {
            try { await service.RegistrarAsync(model, ct); }
            catch (PVHSAUDE.Application.AppService.ServiceException ex) when (ex.Error is PVHSAUDE.Application.AppService.ServiceError.Validation or PVHSAUDE.Application.AppService.ServiceError.Conflict) { }
            return Accepted();
        });

    [HttpPost("confirmacao/solicitar"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> SolicitarConfirmacao(SolicitarConfirmacaoAcessoVm model, CancellationToken ct) =>
        Executar(async () => { await (confirmacao ?? throw new InvalidOperationException("Serviço de confirmação indisponível.")).SolicitarAsync(model.Cpf, ct); return Accepted(); });

    [HttpPost("confirmacao/validar"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> ValidarConfirmacao(ConfirmacaoAcessoBeneficiarioVm model, CancellationToken ct) =>
        Executar(async () => { await (confirmacao ?? throw new InvalidOperationException("Serviço de confirmação indisponível.")).ConfirmarAsync(model.Cpf, model.Codigo, model.NovaSenha, ct); return NoContent(); });

    [HttpPost("senha/solicitar"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> SolicitarRecuperacao(SolicitarConfirmacaoAcessoVm model, CancellationToken ct) =>
        Executar(async () => { await (recuperacao ?? throw new InvalidOperationException("Serviço de recuperação indisponível.")).SolicitarAsync(model.Cpf, ct); return Accepted(); });

    [HttpPost("senha/redefinir"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> RedefinirSenha(RecuperacaoSenhaBeneficiarioVm model, CancellationToken ct) =>
        Executar(async () => { await (recuperacao ?? throw new InvalidOperationException("Serviço de recuperação indisponível.")).RedefinirAsync(model.Cpf, model.Codigo, model.NovaSenha, ct); return NoContent(); });

    [HttpPost("senha/alterar"), Authorize(Roles = "Beneficiario"), EnableRateLimiting("login")]
    public Task<IActionResult> AlterarSenha(AlteracaoSenhaBeneficiarioVm model, CancellationToken ct) =>
        Executar(async () =>
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)) return Unauthorized();
            await (alteracao ?? throw new InvalidOperationException("Serviço de alteração indisponível.")).AlterarAsync(usuarioId, model.SenhaAtual, model.NovaSenha, ct);
            return NoContent();
        });

    [HttpPost("emitir"), Authorize(Roles = "Administrador")]
    public Task<IActionResult> Emitir(EmitirAcessoBeneficiarioVm model, CancellationToken ct) =>
        Executar(async () => Ok(await service.EmitirAcessoAsync(model.Cpf, ct)));

    [HttpGet("contas"), Authorize(Roles = "Administrador")]
    public Task<IActionResult> Contas(CancellationToken ct) =>
        Executar(async () => Ok(await service.ListarContasAsync(ct)));

    [HttpPost("contas/{usuarioId:guid}/bloquear"), Authorize(Roles = "Administrador")]
    public Task<IActionResult> Bloquear(Guid usuarioId, CancellationToken ct) =>
        Executar(async () => { await service.DefinirBloqueioAsync(usuarioId, true, ct); return NoContent(); });

    [HttpPost("contas/{usuarioId:guid}/reativar"), Authorize(Roles = "Administrador")]
    public Task<IActionResult> Reativar(Guid usuarioId, CancellationToken ct) =>
        Executar(async () => { await service.DefinirBloqueioAsync(usuarioId, false, ct); return NoContent(); });

    [HttpGet("sessao"), Authorize(Roles = "Beneficiario")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Sessao() => Ok(Array.Empty<string>());

    [HttpGet("me"), Authorize(Roles = "Beneficiario")]
    public Task<IActionResult> Me(CancellationToken ct) => Executar(async () =>
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)) return Unauthorized();
        return Ok(await service.MinhaAreaAsync(usuarioId, ct));
    });

    [HttpGet("carteirinha/token"), Authorize(Roles = "Beneficiario")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> TokenCarteirinha([FromServices] PVHSAUDE.Api.Services.CarteirinhaToken tokens, CancellationToken ct) => Executar(async () =>
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return Unauthorized();
        var model = await service.MinhaAreaAsync(id, ct);
        if (PVHSAUDE.Application.AppService.RegraSituacaoCarteirinha.Avaliar(model.Status, model.DataInicio, model.DataValidade, DateTime.Today)
            != PVHSAUDE.Application.AppService.SituacaoCarteirinha.Ativa)
            return StatusCode(403);
        return Ok(new { Token = tokens.Emitir(model.Id, model.Codigo) });
    });

    [HttpGet("pendentes"), Authorize(Roles = "Administrador")]
    public Task<IActionResult> Pendentes(CancellationToken ct) =>
        Executar(async () => Ok(await service.ListarPendentesAsync(ct)));

    [HttpPost("pendentes/{usuarioId:guid}/aprovar"), Authorize(Roles = "Administrador")]
    public Task<IActionResult> Aprovar(Guid usuarioId, AprovarAcessoBeneficiarioVm model, CancellationToken ct) =>
        Executar(async () => { await service.AprovarAsync(usuarioId, model.BeneficiarioId, ct); return NoContent(); });
}

public record AprovarAcessoBeneficiarioVm(Guid BeneficiarioId);
public record EmitirAcessoBeneficiarioVm(string Cpf);
public record SolicitarConfirmacaoAcessoVm(string Cpf);
