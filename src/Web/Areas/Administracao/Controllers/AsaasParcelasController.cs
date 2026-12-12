using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using Web.Services;

namespace PVHSAUDE.Web.Areas.Administracao.Controllers;

/// <summary>
/// Primeiro painel visual de parcelas: consulta de metadados sem operações financeiras.
/// </summary>
[Area("Administracao")]
[Authorize(Roles = "Administrador")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AsaasParcelasController(
    AsaasWebhookMonitoramentoApiClient monitoramento) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(
        string? estado, int pagina = 1, CancellationToken ct = default)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Configurar))
            return Forbid();
        if (pagina is < 1 or > 1000 ||
            (estado is not null && estado is not (
                "Pendente" or "Reservado" or "Concluido" or "FalhaDefinitiva")))
            return BadRequest();

        try
        {
            var painel = await monitoramento.ConsultarAsync(estado, pagina, ct);
            return View(new AsaasParcelasPainelVm(
                painel, estado, painel is null
                    ? "Monitoramento administrativo do Sandbox ainda desativado."
                    : null));
        }
        catch (HttpRequestException ex) when (
            ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        { return Challenge(); }
        catch (HttpRequestException ex) when (
            ex.StatusCode == System.Net.HttpStatusCode.Forbidden)
        { return Forbid(); }
        catch (HttpRequestException)
        {
            return View(new AsaasParcelasPainelVm(
                null, estado, "Não foi possível consultar os eventos no Sandbox."));
        }
    }
}
public sealed record AsaasParcelasPainelVm(
    AsaasWebhookMonitoramentoWebVm? Painel,
    string? Estado,
    string? Mensagem);
