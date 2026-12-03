using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/portal-credenciado"), Authorize(Roles = "Credenciado")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PortalCredenciadoController(AutenticacaoCredenciadoService autenticacao, IMapper mapper, IAppJwtService jwt) : ControllerBase
{
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginVm model, CancellationToken ct)
    {
        var conta = await autenticacao.AutenticarAsync(model.Email, model.Senha, ct);
        if (conta is null) return Unauthorized();
        var usuario = mapper.Map<UsuarioVm>(conta);
        usuario.Menus = [];
        var token = jwt.GenereteToken(usuario);
        HttpContext.Items["Auditoria.AtorId"] = conta.Id;
        if (conta.CredenciadoId is Guid estabelecimento)
            HttpContext.Items["Auditoria.CredenciadoId"] = estabelecimento;
        return Ok(new { Token = token });
    }

    [HttpPost("validar"), EnableRateLimiting("login")]
    public async Task<IActionResult> Validar(ConsultaCarteirinhaVm model,
        [FromServices] PVHSAUDE.Api.Services.CarteirinhaToken tokens,
        [FromServices] ElegibilidadeCarteirinhaService elegibilidade, CancellationToken ct)
    {
        var identificacao = tokens.Ler(model.Token);
        if (identificacao is null) return BadRequest(new { Resultado = "CODIGO_INVALIDO" });
        var apto = await elegibilidade.ConsultarAsync(identificacao.Id, identificacao.Codigo, DateTime.UtcNow.AddHours(-4).Date, ct);
        return Ok(new { Resultado = apto ? "APTO" : "INAPTO" });
    }

    public sealed record ConsultaCarteirinhaVm([property: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(4096)] string Token);

    [HttpGet("sessao")]
    public IActionResult Sessao() => NoContent();
}
