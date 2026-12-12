using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

/// <summary>
/// Operacao manual de webhooks parcelados no Sandbox, sem baixa financeira.
/// Nenhuma rota e operacional sem as flags e autorizacoes independentes.
/// </summary>
[ApiController]
[Authorize(Roles = "Administrador")]
[Route("api/integracoes/asaas/admin/parcelas")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AsaasParcelasAdminController(
    AsaasWebhookParcelasDecisaoSupervisionada decisoes,
    AsaasParcelasPendenciasService pendencias,
    IConfiguration config,
    AsaasParcelasPainelConsultaService detalhes,
    AsaasParcelasElegibilidadeService elegibilidade,
    AsaasParcelasRiscoCarteirinhaService risco,
    AsaasParcelasVencimentosService vencimentos) : ControllerBase
{
    private bool Autorizado =>
        User.IsInRole("Administrador") &&
        AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Configurar);

    private bool Habilitado => decisoes.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:AdminInstallmentReviewEnabled");

    private bool IdentidadeValida(out string responsavel)
    {
        responsavel = "";
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ||
            id == Guid.Empty) return false;
        responsavel = id.ToString("N");
        return true;
    }

    // Somente leitura do ledger local, sem consulta externa ou dados do pagador.
    [HttpGet("{vinculoId:guid}")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Detalhes(Guid vinculoId, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!detalhes.Habilitado)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (vinculoId == Guid.Empty) return BadRequest();
        var resultado = await detalhes.ConsultarAsync(vinculoId, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    // Previa apenas: mesmo quitacao integral nao autoriza liberacao automatica.
    [HttpGet("{vinculoId:guid}/elegibilidade")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Elegibilidade(Guid vinculoId, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!elegibilidade.Habilitado)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (vinculoId == Guid.Empty) return BadRequest();
        try { return Ok(await elegibilidade.AvaliarAsync(vinculoId, ct)); }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return NotFound(); }
    }

    // Analise de risco informativa. Nenhuma alteracao de carteira ou contrato.
    [HttpGet("{vinculoId:guid}/risco-carteirinha")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> RiscoCarteirinha(Guid vinculoId, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!risco.Habilitado)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (vinculoId == Guid.Empty) return BadRequest();
        try { return Ok(await risco.AvaliarAsync(vinculoId, ct)); }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return NotFound(); }
    }

    // POST supervisionado faz apenas GET Asaas e grava snapshots no SQL.
    [HttpPost("{vinculoId:guid}/conferir-vencimentos")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ConferirVencimentos(Guid vinculoId, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!vencimentos.Habilitado)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (vinculoId == Guid.Empty) return BadRequest();
        try
        {
            var resultado = await vencimentos.ConferirAsync(vinculoId, ct);
            HttpContext.Items["Auditoria.AlvoId"] = vinculoId.ToString("N");
            return Ok(resultado);
        }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }

    [HttpPost("encaminhar")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Encaminhar(
        [FromBody] AsaasParcelasEncaminharAdminVm? model, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out var responsavel)) return Unauthorized();
        if (!Habilitado) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (model is null || model.Reserva is null ||
            string.IsNullOrWhiteSpace(model.Reserva.EventoId) ||
            model.Reserva.EventoId.Length > 150 ||
            model.Reserva.LeaseId == Guid.Empty ||
            model.Reserva.Tentativas is < 1 or > 3 ||
            model.Reserva.LeaseAteUtc.Kind != DateTimeKind.Utc ||
            string.IsNullOrWhiteSpace(model.Justificativa) ||
            model.Justificativa.Length is < 12 or > 500 ||
            model.Justificativa.Any(char.IsControl))
            return BadRequest();

        var lease = new AsaasEventoFilaReserva(model.Reserva.EventoId,
            model.Reserva.LeaseId, model.Reserva.LeaseAteUtc, model.Reserva.Tentativas);
        try
        {
            if (!await decisoes.EncaminharEConcluirAsync(
                lease, responsavel, model.Justificativa, ct)) return Conflict();
            HttpContext.Items["Auditoria.AlvoId"] = lease.EventoId;
            return NoContent();
        }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }

    [HttpPost("conciliar-pendencias")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ConciliarPendencias(
        [FromBody] AsaasParcelasConciliarAdminVm? model, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!Habilitado ||
            !config.GetValue<bool>("Asaas:Sandbox:AdminInstallmentReconciliationEnabled"))
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (model is null || model.VinculoId == Guid.Empty)
            return BadRequest();
        try
        {
            // No maximo 25 eventos por chamada, sem worker ou agendamento.
            // Resultados nao incluem payloads, credenciais nem dados do pagador.
            var resultado = await pendencias.ReprocessarAsync(model.VinculoId, ct);
            HttpContext.Items["Auditoria.AlvoId"] = model.VinculoId.ToString("N");
            return Ok(resultado);
        }
        catch (ArgumentException) { return BadRequest(); }
        catch (InvalidOperationException) { return Conflict(); }
    }
}

public sealed record AsaasParcelasEncaminharAdminVm(
    AsaasWebhookReservaAdminVm Reserva, string Justificativa);
public sealed record AsaasParcelasConciliarAdminVm(Guid VinculoId);
