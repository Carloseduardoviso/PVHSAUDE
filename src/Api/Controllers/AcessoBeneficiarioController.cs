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
            // CPF alone does not prove identity. Restrict this flow to local development.
            if (ControllerContext.HttpContext is { } context &&
                !context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment())
                return StatusCode(403, new { mensagem = "Solicite uma credencial individual para ativar seu acesso." });
            await service.RegistrarAsync(model, ct);
            return StatusCode(201);
        });

    [HttpPost("ativar"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> Ativar(AtivacaoCredencialBeneficiarioVm model, CancellationToken ct) =>
        Executar(async () =>
        {
            await service.AtivarCredencialAsync(model, ct);
            return NoContent();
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
    public Task<IActionResult> Me([FromServices] PVHSAUDE.Application.AppService.ElegibilidadeCarteirinhaService elegibilidade, CancellationToken ct) => Executar(async () =>
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)) return Unauthorized();
        var model = await service.MinhaAreaAsync(usuarioId, ct); return Ok(model with { AptaAtendimento = await elegibilidade.ConsultarAsync(model.Id, model.Codigo, DateTime.UtcNow.AddHours(-4).Date, ct) });
    });

    [HttpGet("financeiro"), Authorize(Roles = "Beneficiario")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Financeiro(
        [FromServices] PVHSAUDE.Api.Services.FinanceiroBeneficiarioConsultaService financeiro,
        [FromServices] PVHSAUDE.Api.Services.AsaasMensalidadeCheckoutService checkout,
        CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)) return Unauthorized();
        var resultado = await financeiro.ConsultarAsync(usuarioId, ct);
        return resultado is null ? Forbid() : Ok(resultado with { PagamentoOnlineHabilitado=checkout.EmissaoDisponivel,AmbienteAsaas=checkout.AmbienteAsaas });
    }

    [HttpGet("financeiro/mensalidades/{mensalidadeId:guid}/checkout"), Authorize(Roles = "Beneficiario")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> CheckoutMensalidade(Guid mensalidadeId,
        [FromServices] PVHSAUDE.Api.Services.AsaasMensalidadeCheckoutService checkout,
        CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)) return Unauthorized();
        var resumo = await checkout.ResumoAsync(usuarioId, mensalidadeId, ct);
        return resumo is null ? NotFound() : Ok(resumo);
    }

    [HttpPost("financeiro/mensalidades/{mensalidadeId:guid}/checkout"), Authorize(Roles = "Beneficiario")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ConfirmarCheckoutMensalidade(Guid mensalidadeId,
        [FromBody] ConfirmarCheckoutMensalidadeVm entrada,
        [FromServices] PVHSAUDE.Api.Services.AsaasMensalidadeCheckoutService checkout,
        CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)) return Unauthorized();
        if (entrada is null || entrada.Confirmar != true) return BadRequest("Confirmacao explicita obrigatoria.");
        var ambiente=checkout.AmbienteAsaas;
        if(ambiente is not ("Sandbox" or "Production") ||
            (entrada.AmbienteAsaas is null ? ambiente!="Sandbox" : entrada.AmbienteAsaas!=ambiente))return Conflict("Ambiente de pagamento divergente.");
        try
        {
            var resultado = await checkout.ConfirmarAsync(usuarioId, mensalidadeId, entrada.Meio, ct);
            return resultado is null ? NotFound() : Ok(resultado);
        }
        catch (ArgumentException) { return BadRequest("Forma de pagamento invalida."); }
        catch (InvalidOperationException) { return Conflict("Cobranca indisponivel ou ja reservada. Consulte a segunda via e a conciliacao."); }
    }

    [HttpGet("financeiro/mensalidades/{mensalidadeId:guid}/segunda-via"), Authorize(Roles = "Beneficiario")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> SegundaViaAsaas(Guid mensalidadeId,
        [FromServices] PVHSAUDE.Api.Services.AsaasSegundaViaBeneficiarioService segundaVia,
        CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)) return Unauthorized();
        var resultado = await segundaVia.ConsultarAsync(usuarioId, mensalidadeId, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    [HttpGet("carteirinha/token"), Authorize(Roles = "Beneficiario")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> TokenCarteirinha([FromServices] PVHSAUDE.Api.Services.CarteirinhaToken tokens, [FromServices] PVHSAUDE.Application.AppService.ElegibilidadeCarteirinhaService elegibilidade, CancellationToken ct) => Executar(async () =>
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return Unauthorized();
        var model = await service.MinhaAreaAsync(id, ct);
        if (!await elegibilidade.ConsultarAsync(model.Id, model.Codigo, DateTime.UtcNow.AddHours(-4).Date, ct))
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

public sealed record ConfirmarCheckoutMensalidadeVm(string Meio, bool Confirmar,string? AmbienteAsaas=null);
public record AprovarAcessoBeneficiarioVm(Guid BeneficiarioId);
public record EmitirAcessoBeneficiarioVm(string Cpf);
public record SolicitarConfirmacaoAcessoVm(string Cpf);
