using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
using Microsoft.AspNetCore.RateLimiting;
namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("Auth")]
public class AuthController(IAuthService service, PVHSAUDE.Api.Services.LimiteLoginBeneficiario? limite = null) : ServiceController
{
    [HttpGet("sessao"), Authorize]
    public IActionResult Sessao() => Ok(User.FindAll(AcessoMenu.Claim).Select(x => x.Value).ToArray());
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> Login(LoginVm vm, CancellationToken ct) => Executar(async () => Ok(await service.LoginAsync(vm, ct)));
    [HttpPost("beneficiario"), AllowAnonymous, EnableRateLimiting("login")]
    public Task<IActionResult> LoginBeneficiario(LoginCpfBeneficiarioVm vm, CancellationToken ct)
    {
        if (limite is not null && !limite.Permitir(vm.Cpf))
            return Task.FromResult<IActionResult>(StatusCode(429));
        return Executar(async () => Ok(await service.LoginCpfAsync(vm, ct)));
    }
}
