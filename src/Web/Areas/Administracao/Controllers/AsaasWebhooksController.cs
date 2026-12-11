using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.ViewModels;
using Web.Services;

namespace PVHSAUDE.Web.Areas.Administracao.Controllers;

/// <summary>Painel de acompanhamento de webhooks Sandbox, sem comandos financeiros.</summary>
[Area("Administracao")]
[Authorize(Roles = "Administrador")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AsaasWebhooksController(AsaasWebhookMonitoramentoApiClient api) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? estado, int pagina = 1,
        CancellationToken ct = default)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Configurar))
            return Forbid();
        if (pagina is < 1 or > 1000 ||
            (estado is not null && estado is not ("Pendente" or "Reservado"
                or "Concluido" or "FalhaDefinitiva"))) return BadRequest();

        try
        {
            var painel = await api.ConsultarAsync(estado, pagina, ct);
            return View(new AsaasWebhookPainelPaginaVm(painel,
                painel is null ? "O monitoramento Sandbox ainda nao foi habilitado." : null));
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden)
        { return Forbid(); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        { return Challenge(); }
        catch (HttpRequestException)
        { return View(new AsaasWebhookPainelPaginaVm(null, "Nao foi possivel consultar a API Asaas.")); }
    }
}

public sealed record AsaasWebhookPainelPaginaVm(
    AsaasWebhookMonitoramentoWebVm? Painel, string? Mensagem);
