using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.ViewModels;
using Web.Services;
namespace PVHSAUDE.Web.Areas.Administracao.Controllers;
public sealed record PainelFinanceiroVm(DateTime Inicio, DateTime Fim, IndicadoresFinanceirosVm? Indicadores,
    IReadOnlyList<BeneficiarioInadimplenciaVm> Inadimplentes, string? Erro);
public sealed record ConsultaAsaasAdministrativaVm(Guid BeneficiarioId, DateTime Inicio, DateTime Fim,
    IReadOnlyList<AsaasCobrancaAdminVm> Cobrancas, string? Erro);
[Area("Administracao"), Authorize(Roles = "Administrador,Gestor")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinanceiroController(FinanceiroApiClient api) : Controller
{
    [HttpGet]
    public async Task<IActionResult> CobrancasAsaas(Guid beneficiarioId, DateTime? inicio,
        DateTime? fim, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        var hoje = DateTime.UtcNow.AddHours(-4).Date;
        var a = inicio?.Date ?? new DateTime(hoje.Year, hoje.Month, 1);
        var b = fim?.Date ?? new DateTime(a.Year, a.Month, DateTime.DaysInMonth(a.Year, a.Month));
        if (!ModelState.IsValid || beneficiarioId == Guid.Empty || a == default ||
            b < a || (b - a).TotalDays > 366) return BadRequest();
        try
        {
            var itens = await api.ConsultarCobrancasAsaasAsync(beneficiarioId, a, b, ct);
            return itens is null ? StatusCode(503) : View(new ConsultaAsaasAdministrativaVm(beneficiarioId, a, b, itens, null));
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden) { return Forbid(); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized) { return Challenge(); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict)
        { return View(new ConsultaAsaasAdministrativaVm(beneficiarioId, a, b, [], "Consulta excede 500 cobrancas; reduza o periodo.")); }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    public async Task<IActionResult> Index(DateTime? inicio, DateTime? fim, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        var hoje = DateTime.UtcNow.AddHours(-4).Date;
        var a = inicio?.Date ?? new DateTime(hoje.Year, hoje.Month, 1);
        var b = fim?.Date ?? new DateTime(a.Year, a.Month, DateTime.DaysInMonth(a.Year, a.Month));
        if (!ModelState.IsValid || a == default || b < a || (b-a).TotalDays > 366)
            return View(new PainelFinanceiroVm(a,b,null,[],"Periodo invalido."));
        try
        {
            var indicadores = await api.IndicadoresAsync(a,b,ct);
            var inadimplentes = await api.InadimplentesAsync(ct);
            if (indicadores is null || inadimplentes is null) throw new HttpRequestException();
            ViewBag.MensalidadesGrafico = await api.MensalidadesAsync(a,b,null,null,ct);
            return View(new PainelFinanceiroVm(a,b,indicadores,inadimplentes,null));
        }
        catch (HttpRequestException) { return View(new PainelFinanceiroVm(a,b,null,[],"Nao foi possivel carregar os dados financeiros.")); }
    }
    [HttpGet]
    public async Task<IActionResult> ExportarInadimplencia(CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        try
        {
            var itens = await api.InadimplentesAsync(ct);
            if (itens is null) return StatusCode(503);
            var cultura = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
            var csv = new System.Text.StringBuilder("Beneficiario;Parcelas;Saldo vencido;Primeiro vencimento;Dias de atraso\r\n");
            foreach (var x in itens)
                csv.AppendLine(string.Join(";", CampoCsv(x.Beneficiario), x.QuantidadeVencidas.ToString(cultura),
                    x.SaldoVencido.ToString("F2", cultura), x.PrimeiroVencimento.ToString("dd/MM/yyyy"), x.MaiorAtrasoDias.ToString(cultura)));
            return File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
                "text/csv; charset=utf-8", "inadimplencia.csv");
        }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    private static string CampoCsv(string valor)
    {
        if (valor.TrimStart().StartsWith("=") || valor.TrimStart().StartsWith("+") ||
            valor.TrimStart().StartsWith("-") || valor.TrimStart().StartsWith("@") ||
            valor.StartsWith("\t") || valor.StartsWith("\r") || valor.StartsWith("\n"))
            valor = "'" + valor;
        return "\"" + valor.Replace("\"", "\"\"") + "\"";
    }

    [HttpGet]
    public async Task<IActionResult> Historico(Guid id, DateTime inicio, DateTime fim, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        if (!ModelState.IsValid || id == Guid.Empty || inicio == default || fim.Date < inicio.Date ||
            (fim.Date-inicio.Date).TotalDays > 366) return BadRequest();
        try
        {
            var dados = await api.HistoricoAsync(id,inicio,fim,ct);
            return dados is null ? NotFound() : View(dados);
        }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    [HttpGet]
    public async Task<IActionResult> Contratos(Guid? beneficiarioId, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerenciarContratos)) return Forbid();
        try
        {
            ViewBag.Beneficiarios = (await api.BeneficiariosAsync(ct)).OrderBy(x => x.Nome)
                .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(x.Nome, x.Id.ToString(), x.Id == beneficiarioId)).ToList();
            ViewBag.BeneficiarioId = beneficiarioId;
            return View(beneficiarioId.HasValue && beneficiarioId != Guid.Empty ? await api.ContratosAsync(beneficiarioId.Value,ct) : new List<ContratoAdminVm>());
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden) { return StatusCode(403); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized) { return Challenge(); }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CriarContrato(ContratoFormVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerenciarContratos)) return Forbid();
        if (!ModelState.IsValid || model.BeneficiarioId == Guid.Empty || model.DataContratacao == default ||
            model.PrimeiroVencimento.Date < model.DataContratacao.Date)
            TempData["Erro"] = "Dados contratuais invalidos.";
        else
        {
            try { await api.CriarContratoAsync(model,ct); TempData["Sucesso"] = "Contrato criado."; }
            catch (HttpRequestException) { TempData["Erro"] = "Nao foi possivel confirmar a criacao. Consulte a lista antes de tentar novamente."; }
        }
        return RedirectToAction(nameof(Contratos),new { beneficiarioId = model.BeneficiarioId });
    }
    [HttpGet]
    public async Task<IActionResult> Mensalidades(DateTime? inicio, DateTime? fim,
        PVHSAUDE.Domain.Enuns.StatusPagamento? situacao, Guid? beneficiarioId, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        var hoje = DateTime.UtcNow.AddHours(-4).Date;
        var a = inicio?.Date ?? new DateTime(hoje.Year, hoje.Month, 1);
        var b = fim?.Date ?? new DateTime(hoje.Year, hoje.Month, DateTime.DaysInMonth(hoje.Year, hoje.Month));
        if (!ModelState.IsValid || a == default || b < a || (b-a).TotalDays > 366 || beneficiarioId == Guid.Empty ||
            (situacao.HasValue && !Enum.IsDefined(situacao.Value))) return BadRequest();
        ViewBag.Inicio = a.ToString("yyyy-MM-dd");
        ViewBag.Fim = b.ToString("yyyy-MM-dd");
        ViewBag.Situacao = situacao;
        ViewBag.BeneficiarioId = beneficiarioId;
        try { return View(await api.MensalidadesAsync(a,b,situacao,beneficiarioId,ct)); }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    [HttpGet]
    public async Task<IActionResult> RegistrarPagamento(Guid contratoId, Guid mensalidadeId,
        DateTime inicio, DateTime fim, Guid? beneficiarioId, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.RegistrarPagamento)) return Forbid();
        if (contratoId == Guid.Empty || mensalidadeId == Guid.Empty || inicio == default ||
            fim.Date < inicio.Date || (fim.Date-inicio.Date).TotalDays > 366) return BadRequest();
        try
        {
            var itens = await api.MensalidadesAsync(inicio, fim, null, beneficiarioId, ct);
            var parcela = itens.SingleOrDefault(x => x.Id == mensalidadeId && x.ContratoId == contratoId);
            if (parcela is null) return NotFound();
            if (parcela.Saldo <= 0 || parcela.Situacao == PVHSAUDE.Domain.Enuns.StatusPagamento.Cancelado)
                return BadRequest("Cobranca sem saldo disponivel.");
            ViewBag.Parcela = parcela;
            return View(new PagamentoManualFormVm {
                ContratoId = contratoId, MensalidadeId = mensalidadeId,
                SolicitacaoId = Guid.NewGuid(), Valor = parcela.Saldo,
                DataPagamento = DateTime.UtcNow.AddHours(-4).Date,
                Inicio = inicio.Date, Fim = fim.Date, BeneficiarioId = beneficiarioId
            });
        }
        catch (HttpRequestException) { return StatusCode(503); }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarPagamento(PagamentoManualFormVm model, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.RegistrarPagamento)) return Forbid();
        if (model.ContratoId == Guid.Empty || model.MensalidadeId == Guid.Empty ||
            model.SolicitacaoId == Guid.Empty || !ModelState.IsValid ||
            model.Valor <= 0 || decimal.Round(model.Valor,2) != model.Valor ||
            model.DataPagamento == default || model.DataPagamento.Date > DateTime.UtcNow.AddHours(-4).Date ||
            model.Inicio == default || model.Fim.Date < model.Inicio.Date ||
            (model.Fim.Date-model.Inicio.Date).TotalDays > 366 || model.BeneficiarioId == Guid.Empty)
            return BadRequest("Dados de pagamento invalidos.");

        try
        {
            await api.RegistrarPagamentoAsync(model.ContratoId,model.MensalidadeId,model,ct);
            TempData["Sucesso"] = "Pagamento registrado.";
            return RedirectToAction(nameof(Mensalidades),new { inicio=model.Inicio.ToString("yyyy-MM-dd"),
                fim=model.Fim.ToString("yyyy-MM-dd"), beneficiarioId=model.BeneficiarioId });
        }
        catch (HttpRequestException)
        {
            // Mantem o identificador original para permitir nova tentativa idempotente.
            ViewBag.Erro = "Nao foi possivel confirmar o pagamento. Consulte o extrato antes de tentar novamente.";
            try
            {
                var itens = await api.MensalidadesAsync(model.Inicio,model.Fim,null,model.BeneficiarioId,ct);
                ViewBag.Parcela = itens.SingleOrDefault(x=>x.Id==model.MensalidadeId && x.ContratoId==model.ContratoId);
            }
            catch (HttpRequestException) { }
            return View(model);
        }
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GerarMensalidade(Guid contratoId, Guid beneficiarioId, int numeroParcela, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerarCobrancas)) return Forbid();
        if (!ModelState.IsValid || contratoId == Guid.Empty || beneficiarioId == Guid.Empty || numeroParcela < 1) return BadRequest();
        try { await api.GerarMensalidadeAsync(contratoId,numeroParcela,ct); TempData["Sucesso"]="Mensalidade gerada."; }
        catch (HttpRequestException) { TempData["Erro"]="Nao foi possivel confirmar a geracao. Consulte as mensalidades antes de repetir."; }
        return RedirectToAction(nameof(Contratos),new { beneficiarioId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GerarLote(Guid contratoId, Guid beneficiarioId, DateTime limite, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerarCobrancas)) return Forbid();
        if (!ModelState.IsValid || contratoId == Guid.Empty || beneficiarioId == Guid.Empty || limite == default) return BadRequest();
        try { await api.GerarLoteAsync(contratoId,limite,ct); TempData["Sucesso"]="Geracao em lote concluida."; }
        catch (HttpRequestException) { TempData["Erro"]="Nao foi possivel confirmar a geracao. Consulte as mensalidades antes de repetir."; }
        return RedirectToAction(nameof(Contratos),new { beneficiarioId });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EstornarPagamento(Guid beneficiarioId, Guid contratoId,
        Guid mensalidadeId, Guid pagamentoId, DateTime inicio, DateTime fim, string motivo,
        bool confirmar, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.EstornarPagamento)) return Forbid();
        if (!ModelState.IsValid || beneficiarioId == Guid.Empty || contratoId == Guid.Empty ||
            mensalidadeId == Guid.Empty || pagamentoId == Guid.Empty || inicio == default ||
            fim.Date < inicio.Date || (fim.Date-inicio.Date).TotalDays > 366 ||
            string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 500 || !confirmar)
            return BadRequest("Confirme o estorno e informe uma justificativa valida.");
        try
        {
            var historico = await api.HistoricoAsync(beneficiarioId,inicio,fim,ct);
            var parcela = historico?.Parcelas.SingleOrDefault(x=>x.Id==mensalidadeId && x.ContratoId==contratoId);
            var pagamento = parcela?.Pagamentos.SingleOrDefault(x=>x.Id==pagamentoId);
            if (pagamento is null) return NotFound();
            if (pagamento.EstornadoEmUtc.HasValue) return Conflict("Pagamento ja estornado.");
            await api.EstornarPagamentoAsync(contratoId,mensalidadeId,pagamentoId,motivo.Trim(),ct);
            TempData["Sucesso"]="Estorno registrado.";
        }
        catch (HttpRequestException)
        {
            TempData["Erro"]="Nao foi possivel confirmar o estorno. Confira o historico antes de repetir.";
        }
        return RedirectToAction(nameof(Historico),new { id=beneficiarioId,inicio=inicio.ToString("yyyy-MM-dd"),fim=fim.ToString("yyyy-MM-dd") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelarCobranca(Guid beneficiarioId, Guid contratoId,
        Guid mensalidadeId, DateTime inicio, DateTime fim, string motivo, bool confirmar, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.CancelarCobranca)) return Forbid();
        if (!ModelState.IsValid || beneficiarioId == Guid.Empty || contratoId == Guid.Empty ||
            mensalidadeId == Guid.Empty || inicio == default || fim.Date < inicio.Date ||
            (fim.Date-inicio.Date).TotalDays > 366 || string.IsNullOrWhiteSpace(motivo) ||
            motivo.Trim().Length > 500 || !confirmar) return BadRequest("Confirme o cancelamento e informe a justificativa.");
        try
        {
            var historico = await api.HistoricoAsync(beneficiarioId,inicio,fim,ct);
            var parcela = historico?.Parcelas.SingleOrDefault(x=>x.Id==mensalidadeId && x.ContratoId==contratoId);
            if (parcela is null) return NotFound();
            if (parcela.DataCancelamento.HasValue || parcela.Pagamentos.Any(x=>!x.EstornadoEmUtc.HasValue))
                return Conflict("Cobranca cancelada ou com pagamentos ativos.");
            await api.CancelarCobrancaAsync(contratoId,mensalidadeId,motivo.Trim(),ct);
            TempData["Sucesso"]="Cobranca cancelada.";
        }
        catch (HttpRequestException)
        {
            TempData["Erro"]="Nao foi possivel confirmar o cancelamento. Confira o historico antes de repetir.";
        }
        return RedirectToAction(nameof(Historico),new { id=beneficiarioId,inicio=inicio.ToString("yyyy-MM-dd"),fim=fim.ToString("yyyy-MM-dd") });
    }

}
