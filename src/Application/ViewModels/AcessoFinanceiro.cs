using System.Security.Claims;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Application.ViewModels;

public enum OperacaoFinanceira
{
    Consultar, GerenciarContratos, GerarCobrancas, RegistrarPagamento,
    EstornarPagamento, CancelarCobranca, ConsultarRelatorios, Configurar
}

public static class AcessoFinanceiro
{
    public const string Menu = "Financeiro";

    public static bool PodeExecutar(ClaimsPrincipal usuario, OperacaoFinanceira operacao)
    {
        if (usuario.Identity?.IsAuthenticated != true ||
            usuario.IsInRole(nameof(Role.Beneficiario)) ||
            usuario.IsInRole(nameof(Role.Credenciado)) ||
            !AcessoMenu.PodeAcessar(usuario, Menu))
            return false;

        var administrador = usuario.IsInRole(nameof(Role.Administrador));
        var gestor = usuario.IsInRole(nameof(Role.Gestor));
        var comum = usuario.IsInRole(nameof(Role.Comum));

        return operacao switch
        {
            OperacaoFinanceira.Consultar => administrador || gestor || comum,
            OperacaoFinanceira.GerenciarContratos or OperacaoFinanceira.GerarCobrancas
                or OperacaoFinanceira.RegistrarPagamento or OperacaoFinanceira.ConsultarRelatorios
                => administrador || gestor,
            OperacaoFinanceira.EstornarPagamento or OperacaoFinanceira.CancelarCobranca
                or OperacaoFinanceira.Configurar => administrador,
            _ => false
        };
    }
}
