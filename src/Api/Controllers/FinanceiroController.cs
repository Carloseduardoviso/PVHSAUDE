using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Api.Services;

namespace PVHSAUDE.Api.Controllers;

[ApiController, Route("api/financeiro"), Authorize(Roles = "Administrador,Gestor,Comum")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinanceiroController(ContratoFinanceiroService contratos,
    MensalidadeFinanceiraService mensalidades, ConsultaMensalidadeService consulta,
    PagamentoFinanceiroService pagamentos, ConsultaInadimplenciaService inadimplencia) : ServiceController
{
    [HttpGet("asaas/cobrancas")]
    public async Task<IActionResult> ConsultarCobrancasAsaas(
        [FromQuery] Guid beneficiarioId, [FromQuery] DateTime inicio, [FromQuery] DateTime fim,
        [FromServices] AsaasConsultaAdministrativaService service, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        if (!ModelState.IsValid || beneficiarioId == Guid.Empty || inicio == default ||
            fim == default || fim.Date < inicio.Date || (fim.Date - inicio.Date).TotalDays > 366)
            return BadRequest("Filtros de consulta invalidos.");
        try { return Ok(await service.ConsultarAsync(beneficiarioId, inicio, fim, ct)); }
        catch (ArgumentException) { return BadRequest("Filtros de consulta invalidos."); }
        catch (InvalidOperationException) { return Conflict("Consulta excede 500 cobrancas; reduza o periodo."); }
    }

    [HttpGet("beneficiarios/selecao")]
    public async Task<IActionResult> SelecionarBeneficiarios(
        [FromServices] PVHSAUDE.Domain.Interfaces.Repository.IEntityRepository<PVHSAUDE.Domain.Entities.Beneficiario> beneficiarios,
        CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerenciarContratos)) return Forbid();
        return await Executar(async () => Ok((await beneficiarios.ListarAsync(null, ct))
            .OrderBy(x => x.Nome).ThenBy(x => x.Id).Select(x => new { x.Id, x.Nome })));
    }

    [HttpPost("contratos")]
    public async Task<IActionResult> CriarContrato(CriarContratoFinanceiroVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerenciarContratos)) return Forbid();
        return await Executar(async () =>
        {
            var id = await contratos.CriarAsync(model.Numero, model.BeneficiarioId,
                model.DataContratacao, model.PrimeiroVencimento, ct);
            HttpContext.Items["Auditoria.AlvoId"] = id;
            return Ok(new { Id = id });
        });
    }

    [HttpGet("contratos")]
    public async Task<IActionResult> ListarContratos([FromQuery] Guid beneficiarioId, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerenciarContratos)) return Forbid();
        if (beneficiarioId == Guid.Empty) return BadRequest();
        return await Executar(async () => Ok((await contratos.ListarPorBeneficiarioAsync(beneficiarioId, ct))
            .OrderByDescending(x => x.DataContratacao).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Numero, x.BeneficiarioId, x.PlanoId, x.Valor,
                x.Periodicidade, x.DataContratacao, x.PrimeiroVencimento, x.DataCancelamento })));
    }

    [HttpGet("contratos/{id:guid}")]
    public async Task<IActionResult> ObterContrato(Guid id, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Consultar)) return Forbid();
        return await Executar(async () =>
        {
            var x = await contratos.ObterAsync(id, ct);
            return Ok(new { x.Id, x.Numero, x.BeneficiarioId, x.PlanoId, x.Valor,
                x.Periodicidade, x.DataContratacao, x.PrimeiroVencimento, x.DataCancelamento });
        });
    }

    [HttpPost("contratos/{id:guid}/mensalidades")]
    public async Task<IActionResult> GerarMensalidade(Guid id, GerarParcelaFinanceiroVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerarCobrancas)) return Forbid();
        return await Executar(async () =>
        {
            var parcelaId = await mensalidades.GerarAsync(id, model.NumeroParcela, ct);
            HttpContext.Items["Auditoria.AlvoId"] = parcelaId;
            return Ok(new { Id = parcelaId });
        });
    }

    [HttpPost("contratos/{id:guid}/mensalidades/lote")]
    public async Task<IActionResult> GerarLote(Guid id, GerarLoteFinanceiroVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerarCobrancas)) return Forbid();
        return await Executar(async () =>
        {
            var quantidade = await mensalidades.GerarAteAsync(id, model.Limite, ct);
            HttpContext.Items["Auditoria.AlvoId"] = id;
            return Ok(new { Quantidade = quantidade });
        });
    }

    [HttpPost("contratos/{contratoId:guid}/mensalidades/{mensalidadeId:guid}/pagamentos")]
    public async Task<IActionResult> RegistrarPagamento(Guid contratoId, Guid mensalidadeId,
        RegistrarPagamentoFinanceiroVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.RegistrarPagamento)) return Forbid();
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId) || usuarioId == Guid.Empty)
            return Unauthorized();
        return await Executar(async () =>
        {
            var id = await pagamentos.RegistrarAsync(contratoId, mensalidadeId, model.SolicitacaoId,
                model.Valor, model.DataPagamento, model.FormaPagamento, usuarioId, model.Observacao, ct);
            HttpContext.Items["Auditoria.AlvoId"] = id;
            return Ok(new { Id = id });
        });
    }

    [HttpPost("contratos/{contratoId:guid}/mensalidades/{mensalidadeId:guid}/pagamentos/{pagamentoId:guid}/estorno")]
    public async Task<IActionResult> EstornarPagamento(Guid contratoId, Guid mensalidadeId, Guid pagamentoId,
        EstornarPagamentoFinanceiroVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.EstornarPagamento)) return Forbid();
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId) || usuarioId == Guid.Empty)
            return Unauthorized();
        return await Executar(async () =>
        {
            await pagamentos.EstornarAsync(contratoId, mensalidadeId, pagamentoId, usuarioId, model.Motivo, ct);
            HttpContext.Items["Auditoria.AlvoId"] = pagamentoId;
            return NoContent();
        });
    }

    [HttpPost("contratos/{contratoId:guid}/mensalidades/{mensalidadeId:guid}/cancelamento")]
    public async Task<IActionResult> CancelarCobranca(Guid contratoId, Guid mensalidadeId,
        CancelarCobrancaFinanceiroVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.CancelarCobranca)) return Forbid();
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId) || usuarioId == Guid.Empty)
            return Unauthorized();
        return await Executar(async () =>
        {
            await pagamentos.CancelarCobrancaAsync(contratoId, mensalidadeId, usuarioId, model.Motivo, ct);
            HttpContext.Items["Auditoria.AlvoId"] = mensalidadeId;
            return NoContent();
        });
    }

    [HttpGet("beneficiarios/{beneficiarioId:guid}/historico")]
    public async Task<IActionResult> ConsultarHistorico(Guid beneficiarioId,
        [FromQuery] DateTime inicio, [FromQuery] DateTime fim,
        [FromServices] HistoricoFinanceiroService historico, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        return await Executar(async () => Ok(await historico.ConsultarAsync(beneficiarioId,
            inicio, fim, DateTime.UtcNow.AddHours(-4).Date, ct)));
    }

    [HttpGet("indicadores")]
    public async Task<IActionResult> ConsultarIndicadores([FromQuery] DateTime inicio,
        [FromQuery] DateTime fim, [FromServices] IndicadoresFinanceirosService indicadores,
        CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        return await Executar(async () => Ok(await indicadores.ConsultarAsync(inicio, fim,
            DateTime.UtcNow.AddHours(-4).Date, ct)));
    }

    [HttpGet("inadimplencia")]
    public async Task<IActionResult> ConsultarInadimplencia([FromQuery] Guid? beneficiarioId, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        return await Executar(async () => Ok(await inadimplencia.ConsultarAsync(
            DateTime.UtcNow.AddHours(-4).Date, beneficiarioId, ct)));
    }

    [HttpGet("mensalidades")]
    public async Task<IActionResult> ConsultarMensalidades([FromQuery] DateTime inicio, [FromQuery] DateTime fim,
        [FromQuery] Guid? beneficiarioId, [FromQuery] StatusPagamento? situacao, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.Consultar)) return Forbid();
        return await Executar(async () => Ok(await consulta.ConsultarAsync(inicio, fim,
            DateTime.UtcNow.AddHours(-4).Date, beneficiarioId, situacao, ct)));
    }
}

public sealed class CriarContratoFinanceiroVm
{
    [Required, StringLength(50)] public string Numero { get; set; } = "";
    public Guid BeneficiarioId { get; set; }
    public DateTime DataContratacao { get; set; }
    public DateTime PrimeiroVencimento { get; set; }
}
public sealed class GerarParcelaFinanceiroVm
{
    [Range(1, int.MaxValue)] public int NumeroParcela { get; set; }
}
public sealed class GerarLoteFinanceiroVm
{
    public DateTime Limite { get; set; }
}

public sealed class RegistrarPagamentoFinanceiroVm
{
    public Guid SolicitacaoId { get; set; }
    public decimal Valor { get; set; }
    public DateTime DataPagamento { get; set; }
    [Required, StringLength(50)] public string FormaPagamento { get; set; } = "";
    [StringLength(500)] public string? Observacao { get; set; }
}
public sealed class EstornarPagamentoFinanceiroVm
{
    [Required, StringLength(500)] public string Motivo { get; set; } = "";
}
public sealed class CancelarCobrancaFinanceiroVm
{
    [Required, StringLength(500)] public string Motivo { get; set; } = "";
}