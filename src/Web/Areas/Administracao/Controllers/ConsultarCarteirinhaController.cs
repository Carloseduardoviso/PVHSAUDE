using Microsoft.AspNetCore.Mvc;
using Web.Services;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Web.Areas.Administracao.Controllers;

[Area("Administracao")]
public sealed class ConsultarCarteirinhaController(BeneficiarioApiClient beneficiarios, FinanceiroApiClient financeiro) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? numero, CancellationToken ct)
    {
        if (!PVHSAUDE.Application.ViewModels.AcessoFinanceiro.PodeExecutar(User, PVHSAUDE.Application.ViewModels.OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        ViewBag.Numero = numero;
        if (string.IsNullOrWhiteSpace(numero)) return View();
        var codigo = numero.Trim();
        if (codigo.Length > 32 || codigo.Any(char.IsControl))
        {
            ModelState.AddModelError(nameof(numero), "Informe um número de carteirinha válido.");
            return View();
        }

        try
        {
            var titulares = await beneficiarios.ListarAsync(ct);
            var inadimplentes = await financeiro.InadimplentesAsync(ct) ?? [];
            ViewBag.IdsInadimplentes = inadimplentes.Select(x => x.BeneficiarioId).ToHashSet();
            var titular = titulares.FirstOrDefault(x => string.Equals(x.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
            if (titular is null)
            {
                var dependente = titulares.SelectMany(t => t.Dependentes.Select(d => (Titular: t, Dependente: d)))
                    .FirstOrDefault(x => string.Equals(x.Dependente.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
                if (dependente.Titular is not null)
                {
                    ViewBag.Titular = dependente.Titular;
                    ViewBag.ResultadoDependente = dependente.Dependente;
                    ViewBag.ResultadoStatus = Status(dependente.Titular.Status, dependente.Titular.DataInicio, dependente.Titular.DataValidade, ((HashSet<Guid>)ViewBag.IdsInadimplentes).Contains(dependente.Titular.BeneficiarioId));
                    ViewBag.ResultadoCodigo = dependente.Dependente.Codigo;
                }
                else ViewBag.NaoEncontrada = true;
                return View();
            }

            ViewBag.Titular = titular;
            ViewBag.ResultadoStatus = Status(titular.Status, titular.DataInicio, titular.DataValidade, ((HashSet<Guid>)ViewBag.IdsInadimplentes).Contains(titular.BeneficiarioId));
            ViewBag.ResultadoCodigo = titular.Codigo;
            ViewBag.ResultadosDependentes = titular.Dependentes.Select(d => new ResultadoDependente(
                d.Codigo, d.Nome, Status(titular.Status, titular.DataInicio, titular.DataValidade, ((HashSet<Guid>)ViewBag.IdsInadimplentes).Contains(titular.BeneficiarioId)))).ToList();
            return View();
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError(string.Empty, "Não foi possível consultar os dados agora. Tente novamente.");
            return View();
        }
    }

    private static string Status(int status, DateTime inicio, DateTime validade, bool inadimplente)
    {
        if (inadimplente || status == (int)StatusBeneficiario.Inadimplente) return "Inadimplente";
        if (status != (int)StatusBeneficiario.Ativo) return status switch
        {
            (int)StatusBeneficiario.Pendente => "Pendente",
            (int)StatusBeneficiario.Cancelado => "Bloqueado — cancelado",
            (int)StatusBeneficiario.EmRenovacao => "Bloqueado — em renovação",
            (int)StatusBeneficiario.Inativo => "Bloqueado — inativo",
            _ => "Indisponível"
        };
        var hoje = DateTime.UtcNow.AddHours(-4).Date;
        if (inicio.Date > hoje) return "Bloqueado — vigência futura";
        if (validade.Date < hoje) return "Bloqueado — validade vencida";
        return "Ativo / Apto";
    }

    public sealed record ResultadoDependente(string Codigo, string Nome, string Situacao);
}
