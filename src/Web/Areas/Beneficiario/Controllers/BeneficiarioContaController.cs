using System.Security.Claims;
using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Web.Areas.Beneficiario.Models;
using Web.Services;

namespace PVHSAUDE.Web.Areas.Beneficiario.Controllers;

[Area("Beneficiario")]
public class BeneficiarioContaController(AcessoBeneficiarioApiClient acessos) : Controller
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Login(string? returnUrl = null, bool sessaoEncerrada = false)
    {
        var sessao = await HttpContext.AuthenticateAsync(BeneficiarioAuthentication.Scheme);
        if (sessao.Succeeded && sessao.Principal?.IsInRole("Beneficiario") == true)
            return LocalRedirect("/Beneficiario/MinhaArea");
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["SessaoEncerrada"] = sessaoEncerrada;
        return View(new LoginCpfBeneficiarioContaVm());
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginCpfBeneficiarioContaVm model, string? returnUrl, CancellationToken ct)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(model);
        try
        {
            var resultado = await acessos.LoginCpfAsync(new LoginCpfBeneficiarioVm { Cpf = model.Cpf, Senha = model.Senha }, ct);
            var login = resultado.Login;
            if (login is null || login.Usuario.Role != Role.Beneficiario || login.Usuario.BeneficiarioId is null)
            {
                ModelState.AddModelError("", "Não foi possível entrar com este CPF e senha. Confira seus dados. Se ainda não possui carteirinha ou acesso, solicite sua carteirinha ou entre em contato com a PVH Saúde.");
                return View(model);
            }
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, login.Usuario.UsuarioId.ToString()),
                new Claim(ClaimTypes.Name, login.Usuario.NomeCompleto ?? "Beneficiário"),
                new Claim(ClaimTypes.Email, login.Usuario.Email ?? ""),
                new Claim(ClaimTypes.Role, Role.Beneficiario.ToString())
            }, BeneficiarioAuthentication.Scheme);
            var properties = new AuthenticationProperties { IsPersistent = false };
            properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = login.Token }]);
            await HttpContext.SignInAsync(BeneficiarioAuthentication.Scheme, new ClaimsPrincipal(identity), properties);
            return LocalRedirect(Url.IsLocalUrl(returnUrl) && returnUrl!.StartsWith("/Beneficiario/MinhaArea", StringComparison.OrdinalIgnoreCase)
                ? returnUrl : "/Beneficiario/MinhaArea");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        { ModelState.AddModelError("", "Muitas tentativas de acesso. Aguarde cinco minutos antes de tentar novamente."); }
        catch (HttpRequestException)
        { ModelState.AddModelError("", "Não foi possível entrar. Tente novamente em instantes."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { ModelState.AddModelError("", "A API demorou para responder. Tente novamente."); }
        return View(model);
    }

    [AllowAnonymous, HttpGet]
    public IActionResult Confirmar(string? cpf = null) =>
        View(new ConfirmacaoBeneficiarioContaVm { Cpf = cpf ?? "" });

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SolicitarCodigo(string cpf, CancellationToken ct)
    {
        try
        {
            await acessos.SolicitarConfirmacaoAsync(cpf ?? "", ct);
            TempData["ConfirmacaoEnviada"] = "Se houver uma solicitação pendente com e-mail cadastrado, enviaremos o código. Aguarde dois minutos antes de reenviar.";
        }
        catch (HttpRequestException)
        {
            TempData["ConfirmacaoEnviada"] = "Não foi possível solicitar o código. Tente novamente ou contate o suporte.";
        }
        return RedirectToAction(nameof(Confirmar), new { cpf });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirmar(ConfirmacaoBeneficiarioContaVm model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (!await acessos.ConfirmarCodigoAsync(model.Cpf, model.Codigo, model.NovaSenha, ct))
            {
                ModelState.AddModelError("", "Código inválido ou expirado. Solicite outro código.");
                return View(model);
            }
            TempData["CadastroConcluido"] = "Conta ativada com sucesso. Entre com seu CPF e senha.";
            return RedirectToAction(nameof(Login));
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError("", "Não foi possível confirmar agora. Tente novamente.");
            return View(model);
        }
    }

    [AllowAnonymous, HttpGet]
    public IActionResult RecuperarSenha() => View(new RecuperacaoSenhaBeneficiarioContaVm());

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SolicitarRecuperacao(string cpf, CancellationToken ct)
    {
        try
        {
            await acessos.SolicitarRecuperacaoAsync(cpf ?? "", ct);
            TempData["RecuperacaoAviso"] = "Se existir um acesso ativo com e-mail cadastrado, enviaremos o código. Aguarde dois minutos antes de solicitar outro.";
        }
        catch (HttpRequestException)
        {
            TempData["RecuperacaoAviso"] = "Não foi possível solicitar o código. Tente novamente.";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            TempData["RecuperacaoAviso"] = "A solicitação demorou para responder. Tente novamente.";
        }
        return RedirectToAction(nameof(RecuperarSenha));
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecuperarSenha(RecuperacaoSenhaBeneficiarioContaVm model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (!await acessos.RedefinirSenhaAsync(model.Cpf, model.Codigo, model.NovaSenha, ct))
            {
                ModelState.AddModelError("", "Código inválido ou expirado. Solicite outro código.");
                return View(model);
            }
            await HttpContext.SignOutAsync(BeneficiarioAuthentication.Scheme);
            TempData["CadastroConcluido"] = "Senha redefinida com sucesso. Entre novamente com sua nova senha.";
            return RedirectToAction(nameof(Login));
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError("", "Não foi possível redefinir a senha agora. Tente novamente.");
            return View(model);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            ModelState.AddModelError("", "A solicitação demorou para responder. Tente novamente.");
            return View(model);
        }
    }

    [AllowAnonymous, HttpGet]
    public IActionResult Cadastro(bool ativar = false) { ViewData["Ativar"] = ativar; return View(new CadastroBeneficiarioContaVm()); }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cadastro(CadastroBeneficiarioContaVm model, CancellationToken ct)
    {
        ViewData["Ativar"] = !string.IsNullOrWhiteSpace(model.CredencialTemporaria);
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (!string.IsNullOrWhiteSpace(model.CredencialTemporaria))
            {
                var sucesso = await acessos.AtivarCredencialAsync(new AtivacaoCredencialBeneficiarioVm(
                    model.Cpf, model.CredencialTemporaria, model.Senha), ct);
                if (!sucesso)
                {
                    ModelState.AddModelError("", "Não foi possível ativar a conta. Confira os dados ou solicite nova credencial à administração.");
                    return View(model);
                }
                TempData["CadastroConcluido"] = "Senha definida com sucesso. Entre com seu CPF e a senha escolhida.";
                return RedirectToAction(nameof(Login));
            }
            var resultadoCadastro = await acessos.RegistrarAsync(new CadastroAcessoBeneficiarioVm
                { Cpf = model.Cpf, Senha = model.Senha }, ct);
            if (resultadoCadastro == HttpStatusCode.Forbidden)
            {
                ModelState.AddModelError("", "Para proteger seus dados, o primeiro acesso exige uma senha temporária emitida pela administração após conferir sua identidade. Use 'Recebi uma senha temporária' abaixo.");
                return View(model);
            }
            if (resultadoCadastro == HttpStatusCode.Conflict)
            {
                // Uma tentativa repetida pode ocorrer após o cadastro ter sido concluído.
                // Não recriar a conta; orientar o titular ou dependente a entrar.
                TempData["CadastroConcluido"] = "Este CPF já possui uma conta. Entre com seu CPF e a senha cadastrada.";
                return RedirectToAction(nameof(Login));
            }
            if (resultadoCadastro != HttpStatusCode.Created)
            {
                ModelState.AddModelError("", "Não foi possível criar a conta. Confira se o CPF possui carteirinha e ainda não possui acesso.");
                return View(model);
            }
            TempData["CadastroConcluido"] = "Conta criada com sucesso! Entre com seu CPF e a senha cadastrada.";
            return RedirectToAction(nameof(Login));
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        { ModelState.AddModelError("", "Muitas solicitações. Aguarde antes de tentar novamente."); }
        catch (HttpRequestException)
        { ModelState.AddModelError("", "Não foi possível solicitar seu acesso. Tente novamente."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { ModelState.AddModelError("", "A API demorou para responder. Tente novamente."); }
        return View(model);
    }
    [Authorize(AuthenticationSchemes = BeneficiarioAuthentication.Scheme, Roles = "Beneficiario"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sair()
    {
        await HttpContext.SignOutAsync(BeneficiarioAuthentication.Scheme);
        return RedirectToAction(nameof(Login));
    }
}
