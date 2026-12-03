using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Infra.Helper.Settings;
using System.Text;

namespace PVHSAUDE.Api.Configs
{
    public static class AuthServiceConfig
    {
        private static async Task<UsuarioVm?> ObterUsuario(IUsuarioService service, Guid id, CancellationToken ct)
        {
            try { return await service.ObterAsync(id, ct); }
            catch (ServiceException ex)
                when (ex.Error == ServiceError.NotFound)
            { return null; }
        }

        public static IServiceCollection AddAuthenticationConfig(this IServiceCollection services)
        {
            var jwtSettings = services.BuildServiceProvider().GetRequiredService<IOptions<JwtSetting>>().Value;

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            }).AddJwtBearer(options =>
            {
                options.SaveToken = true;
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var id = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                        var repo = context.HttpContext.RequestServices.GetRequiredService<PVHSAUDE.Domain.Interfaces.Repository.IEntityRepository<PVHSAUDE.Domain.Entities.Usuario>>();
                        var conta = Guid.TryParse(id, out var guid)
                            ? await repo.ObterAsync(x => x.Id == guid, context.HttpContext.RequestAborted)
                            : null;
                        var usuario = conta is null ? null : context.HttpContext.RequestServices.GetRequiredService<AutoMapper.IMapper>().Map<UsuarioVm>(conta);
                        if (usuario is null || !usuario.Ativo ||
                            usuario.Role == PVHSAUDE.Domain.Enuns.Role.Beneficiario && usuario.BeneficiarioId is null ||
                            context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value != usuario.Role.ToString() ||
                            !string.Equals(context.Principal?.FindFirst("credencial_versao")?.Value, usuario.VersaoCredencial.ToString("N"), StringComparison.OrdinalIgnoreCase))
                            context.Fail("Usuário indisponível ou permissão alterada.");
                        else if (usuario.Role == PVHSAUDE.Domain.Enuns.Role.Beneficiario)
                        {
                            var action = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>();
                            if (action?.ControllerName != "AcessoBeneficiario" ||
                                action.ActionName is not ("Me" or "TokenCarteirinha" or "AlterarSenha" or "Sessao"))
                            {
                                context.Fail("Sessão restrita à área do beneficiário.");
                                return;
                            }
                        }
                        else if (usuario.Role == PVHSAUDE.Domain.Enuns.Role.Credenciado)
                        {
                            var endpoint = context.HttpContext.GetEndpoint();
                            if (endpoint?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()?.ControllerName != "PortalCredenciado")
                            {
                                context.Fail("Sessão restrita ao portal credenciado.");
                                return;
                            }
                            var autorizacao = context.HttpContext.RequestServices.GetRequiredService<AutorizacaoCredenciadoService>();
                            if (conta is null || !conta.Ativo || conta.Role != PVHSAUDE.Domain.Enuns.Role.Credenciado ||
                                conta.VersaoCredencial != usuario.VersaoCredencial || conta.BeneficiarioId != null ||
                                conta.CredenciadoId is not Guid estabelecimento ||
                                !await autorizacao.EstabelecimentoAtivoAsync(estabelecimento, context.HttpContext.RequestAborted))
                                context.Fail("Credenciamento indisponível.");
                            else
                                context.HttpContext.Items["Auditoria.CredenciadoId"] = estabelecimento;
                        }
                        else if (context.Principal?.Identity is System.Security.Claims.ClaimsIdentity identity)
                            AcessoMenu.Atualizar(identity, usuario.Menus);
                    }
                };
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
                    ClockSkew = TimeSpan.Zero
                };
            });

            return services;
        }
    }
}
