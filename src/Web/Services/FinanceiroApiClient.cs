using PVHSAUDE.Application.AppService;
namespace Web.Services;
public sealed class FinanceiroApiClient(HttpClient http)
{
    public Task<List<AsaasCobrancaAdminVm>?> ConsultarCobrancasAsaasAsync(
        Guid beneficiarioId, DateTime inicio, DateTime fim, CancellationToken ct)
        => http.GetFromJsonAsync<List<AsaasCobrancaAdminVm>>(
            $"api/financeiro/asaas/cobrancas?beneficiarioId={beneficiarioId}&inicio={inicio:yyyy-MM-dd}&fim={fim:yyyy-MM-dd}", ct);
    public async Task<List<BeneficiarioSelecaoFinanceiraVm>> BeneficiariosAsync(CancellationToken ct)
        => await http.GetFromJsonAsync<List<BeneficiarioSelecaoFinanceiraVm>>("api/financeiro/beneficiarios/selecao", ct) ?? [];
    public Task<IndicadoresFinanceirosVm?> IndicadoresAsync(DateTime inicio, DateTime fim, CancellationToken ct)
        => http.GetFromJsonAsync<IndicadoresFinanceirosVm>($"api/financeiro/indicadores?inicio={inicio:yyyy-MM-dd}&fim={fim:yyyy-MM-dd}", ct);
    public Task<List<BeneficiarioInadimplenciaVm>?> InadimplentesAsync(CancellationToken ct)
        => http.GetFromJsonAsync<List<BeneficiarioInadimplenciaVm>>("api/financeiro/inadimplencia", ct);
    public Task<HistoricoFinanceiroVm?> HistoricoAsync(Guid id, DateTime inicio, DateTime fim, CancellationToken ct)
        => http.GetFromJsonAsync<HistoricoFinanceiroVm>($"api/financeiro/beneficiarios/{id}/historico?inicio={inicio:yyyy-MM-dd}&fim={fim:yyyy-MM-dd}", ct);
    public async Task<List<MensalidadeConsultaVm>> MensalidadesAsync(DateTime inicio, DateTime fim,
        PVHSAUDE.Domain.Enuns.StatusPagamento? situacao, Guid? beneficiarioId, CancellationToken ct)
        => await http.GetFromJsonAsync<List<MensalidadeConsultaVm>>($"api/financeiro/mensalidades?inicio={inicio:yyyy-MM-dd}&fim={fim:yyyy-MM-dd}" +
            (situacao.HasValue ? $"&situacao={situacao.Value}" : "") +
            (beneficiarioId.HasValue ? $"&beneficiarioId={beneficiarioId.Value}" : ""), ct) ?? [];
    public async Task GerarMensalidadeAsync(Guid id, int numeroParcela, CancellationToken ct)
    {
        using var r = await http.PostAsJsonAsync($"api/financeiro/contratos/{id}/mensalidades",new { NumeroParcela = numeroParcela },ct);
        r.EnsureSuccessStatusCode();
    }
    public async Task GerarLoteAsync(Guid id, DateTime limite, CancellationToken ct)
    {
        using var r = await http.PostAsJsonAsync($"api/financeiro/contratos/{id}/mensalidades/lote",new { Limite = limite },ct);
        r.EnsureSuccessStatusCode();
    }

    public async Task CancelarCobrancaAsync(Guid contratoId, Guid mensalidadeId, string motivo, CancellationToken ct)
    {
        using var r = await http.PostAsJsonAsync($"api/financeiro/contratos/{contratoId}/mensalidades/{mensalidadeId}/cancelamento", new { Motivo = motivo }, ct);
        r.EnsureSuccessStatusCode();
    }

    public async Task EstornarPagamentoAsync(Guid contratoId, Guid mensalidadeId, Guid pagamentoId, string motivo, CancellationToken ct)
    {
        using var r = await http.PostAsJsonAsync($"api/financeiro/contratos/{contratoId}/mensalidades/{mensalidadeId}/pagamentos/{pagamentoId}/estorno", new { Motivo = motivo }, ct);
        r.EnsureSuccessStatusCode();
    }

    public async Task RegistrarPagamentoAsync(Guid contratoId, Guid mensalidadeId,
        PagamentoManualFormVm model, CancellationToken ct)
    {
        using var resposta = await http.PostAsJsonAsync(
            $"api/financeiro/contratos/{contratoId}/mensalidades/{mensalidadeId}/pagamentos",
            new { model.SolicitacaoId, model.Valor, model.DataPagamento,
                model.FormaPagamento, model.Observacao }, ct);
        resposta.EnsureSuccessStatusCode();
    }
    public async Task<List<ContratoAdminVm>> ContratosAsync(Guid id, CancellationToken ct)
        => await http.GetFromJsonAsync<List<ContratoAdminVm>>($"api/financeiro/contratos?beneficiarioId={id}",ct) ?? [];
    public async Task CriarContratoAsync(ContratoFormVm model, CancellationToken ct)
    {
        using var r = await http.PostAsJsonAsync("api/financeiro/contratos",model,ct);
        r.EnsureSuccessStatusCode();
    }
}

public sealed record AsaasCobrancaAdminVm(
    Guid Id, Guid MensalidadeId, int Parcela, string NumeroContrato,
    string? CobrancaAsaasId, string ReferenciaExterna, string Estado,
    string Meio, decimal Valor, DateTime Vencimento,
    bool Confirmado, DateTime? ConfirmadoEmUtc, bool Estornado,
    DateTime? EstornadoEmUtc, string? EventoConfirmacaoId, string? EventoEstornoId,
    AsaasDiagnosticoAdminVm? Diagnostico = null);
public sealed record AsaasDiagnosticoAdminVm(string Estado, IReadOnlyList<string> Alertas);

public sealed record ContratoAdminVm(Guid Id, string Numero, Guid BeneficiarioId, Guid PlanoId,
    decimal Valor, PVHSAUDE.Domain.Enuns.Periodicidade Periodicidade, DateTime DataContratacao,
    DateTime PrimeiroVencimento, DateTime? DataCancelamento);
public sealed class ContratoFormVm
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(50)]
    public string Numero { get; set; } = "";
    public Guid BeneficiarioId { get; set; }
    public DateTime DataContratacao { get; set; }
    public DateTime PrimeiroVencimento { get; set; }
}
public sealed class PagamentoManualFormVm
{
    public Guid ContratoId { get; set; }
    public Guid MensalidadeId { get; set; }
    public Guid SolicitacaoId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(typeof(decimal), "0.01", "999999999999")]
    public decimal Valor { get; set; }
    [System.ComponentModel.DataAnnotations.Required]
    public DateTime DataPagamento { get; set; }
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(50)]
    public string FormaPagamento { get; set; } = "";
    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? Observacao { get; set; }
    public DateTime Inicio { get; set; }
    public DateTime Fim { get; set; }
    public Guid? BeneficiarioId { get; set; }
}
public sealed record BeneficiarioSelecaoFinanceiraVm(Guid Id, string Nome);
