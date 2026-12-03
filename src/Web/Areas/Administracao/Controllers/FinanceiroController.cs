using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.ViewModels;
using Web.Services;
namespace PVHSAUDE.Web.Areas.Administracao.Controllers;
public sealed record PainelFinanceiroVm(DateTime Inicio, DateTime Fim, IndicadoresFinanceirosVm? Indicadores,
    IReadOnlyList<BeneficiarioInadimplenciaVm> Inadimplentes, string? Erro);
[Area("Administracao"), Authorize(Roles = "Administrador,Gestor")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinanceiroController(FinanceiroApiClient api) : Controller
{
    public async Task<IActionResult> Index(DateTime? inicio, DateTime? fim, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.ConsultarRelatorios)) return Forbid();
        var hoje = DateTime.UtcNow.AddHours(-4).Date;
        var a = inicio?.Date ?? new DateTime(hoje.Year, hoje.Month, 1);
        var b = fim?.Date ?? a.AddMonths(1).AddDays(-1);
        if (!ModelState.IsValid || a == default || b < a || (b-a).TotalDays > 366)
            return View(new PainelFinanceiroVm(a,b,null,[],"Periodo invalido."));
        try
        {
            var indicadores = await api.IndicadoresAsync(a,b,ct);
            var inadimplentes = await api.InadimplentesAsync(ct);
            if (indicadores is null || inadimplentes is null) throw new HttpRequestException();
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
    public async Task<IActionResult> Contratos(Guid? beneficiarioId, [FromServices] BeneficiarioApiClient beneficiarios, CancellationToken ct)
    {
        if (!AcessoFinanceiro.PodeExecutar(User, OperacaoFinanceira.GerenciarContratos)) return Forbid();
        try
        {
            ViewBag.Beneficiarios = (await beneficiarios.ListarAsync(ct)).OrderBy(x => x.Nome)
                .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(x.Nome, x.BeneficiarioId.ToString(), x.BeneficiarioId == beneficiarioId)).ToList();
            ViewBag.BeneficiarioId = beneficiarioId;
            return View(beneficiarioId.HasValue && beneficiarioId != Guid.Empty ? await api.ContratosAsync(beneficiarioId.Value,ct) : new List<ContratoAdminVm>());
        }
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
}
