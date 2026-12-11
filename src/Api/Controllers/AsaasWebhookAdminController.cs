using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Api.Controllers;

/// <summary>
/// Revisao administrativa da inbox Sandbox. Nao comprova pagamento e nao
/// disponibiliza payload, tokens de reserva, chaves ou dados pessoais.
/// </summary>
[ApiController]
[Authorize(Roles = "Administrador")]
[Route("api/integracoes/asaas/admin/webhooks")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AsaasWebhookAdminController(
    AsaasWebhookFilaStore fila, AsaasWebhookInspecaoSupervisionada inspecao,
    AsaasWebhookDecisaoSupervisionadaService decisoes,
    IConfiguration configuracao, AsaasWebhookMonitoramentoService? monitoramento = null) : ControllerBase
{
    private bool Autorizado =>
        AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Configurar);

    // A rota pode estar instalada mas nao operacional ate os quatro
    // opt-ins isolados do Sandbox e o gate desta API serem aprovados.
    private bool AcessoHabilitado =>
        configuracao.GetValue<bool>("Asaas:Sandbox:AdminWebhookReviewEnabled") &&
        fila.Habilitado && inspecao.Habilitado && decisoes.Habilitado;

    private bool IdentidadeValida(out string responsavelId)
    {
        responsavelId = "";
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            || id == Guid.Empty) return false;
        responsavelId = id.ToString("N");
        return true;
    }

    [HttpGet("monitoramento")]
    public async Task<IActionResult> Monitoramento(
        [FromQuery] string? estado, [FromQuery] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (monitoramento is null || !monitoramento.Habilitado)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (pagina is < 1 or > 1000 ||
            (estado is not null && estado is not ("Pendente" or "Reservado"
                or "Concluido" or "FalhaDefinitiva"))) return BadRequest();
        return Ok(await monitoramento.ConsultarAsync(estado, pagina, ct));
    }

    [HttpPost("reservar")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Reservar(CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!AcessoHabilitado) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var reserva = await fila.ReservarProximoAsync(ct);
        if (reserva is null) return NoContent();
        // Token de lease e secreto, apenas API de operacao autorizada recebe-o.
        return Ok(reserva);
    }

    [HttpPost("inspecionar")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Inspecionar(
        [FromBody] AsaasWebhookReservaAdminVm model, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!AcessoHabilitado) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (!TryReserva(model, out var reserva)) return BadRequest();
        var resultado = await inspecao.InspecionarAsync(reserva, ct);
        return resultado.Status == "ReservaInvalida" ? Conflict() : Ok(resultado);
    }

    [HttpPost("decidir")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Decidir(
        [FromBody] AsaasWebhookDecisaoAdminVm model, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out var responsavelId)) return Unauthorized();
        if (!AcessoHabilitado) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (!TryReserva(model.Reserva, out var reserva)) return BadRequest();
        if (model.Decisao is not ("EncaminharRevisao" or "Rejeitar") ||
            string.IsNullOrWhiteSpace(model.Justificativa) ||
            model.Justificativa.Length is < 12 or > 500 ||
            model.Justificativa.Any(char.IsControl)) return BadRequest();
        try
        {
            var registrado = await decisoes.RegistrarAsync(reserva, model.Decisao,
                responsavelId, model.Justificativa, ct);
            if (!registrado) return Conflict();
            HttpContext.Items["Auditoria.AlvoId"] = reserva.EventoId;
            return NoContent();
        }
        catch (ArgumentException) { return BadRequest(); }
    }

    [HttpGet("auditoria/{eventoId}")]
    public async Task<IActionResult> Auditoria(string eventoId, CancellationToken ct)
    {
        if (!Autorizado) return Forbid();
        if (!IdentidadeValida(out _)) return Unauthorized();
        if (!AcessoHabilitado) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150) return BadRequest();
        var auditoria = await decisoes.ConsultarAsync(eventoId, ct);
        if (auditoria is null) return NotFound();
        return Ok(new AsaasWebhookAuditoriaAdminVm(auditoria.EventoId,
            auditoria.Decisao, auditoria.ResponsavelId, auditoria.Justificativa,
            auditoria.Tentativa, auditoria.RegistradoEmUtc));
    }

    private static bool TryReserva(AsaasWebhookReservaAdminVm? model,
        out AsaasEventoFilaReserva reserva)
    {
        reserva = default!;
        if (model is null || string.IsNullOrWhiteSpace(model.EventoId) ||
            model.EventoId.Length > 150 || model.LeaseId == Guid.Empty ||
            model.Tentativas is < 1 or > 3) return false;
        reserva = new(model.EventoId, model.LeaseId, model.LeaseAteUtc, model.Tentativas);
        return true;
    }
}

public sealed record AsaasWebhookReservaAdminVm(
    string EventoId, Guid LeaseId, DateTime LeaseAteUtc, int Tentativas);
public sealed record AsaasWebhookDecisaoAdminVm(
    AsaasWebhookReservaAdminVm Reserva, string Decisao, string Justificativa);
public sealed record AsaasWebhookAuditoriaAdminVm(
    string EventoId, string Decisao, string ResponsavelId, string Justificativa,
    int Tentativa, DateTime RegistradoEmUtc);
