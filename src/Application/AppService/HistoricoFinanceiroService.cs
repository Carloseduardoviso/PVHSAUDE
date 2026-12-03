using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Domain.Services;

namespace PVHSAUDE.Application.AppService;

public sealed record HistoricoPagamentoVm(Guid Id, decimal Valor, DateTime DataPagamento,
    string FormaPagamento, string? Observacao, Guid RegistradoPorId, DateTime RegistradoEmUtc,
    Guid? EstornadoPorId, DateTime? EstornadoEmUtc, string? MotivoEstorno);
public sealed record HistoricoParcelaVm(Guid Id, Guid ContratoId, int Parcela, DateTime Competencia,
    DateTime Vencimento, ResumoFinanceiro Resumo, DateTime? DataCancelamento,
    Guid? CanceladoPorId, DateTime? CanceladoEmUtc, string? MotivoCancelamento,
    IReadOnlyList<HistoricoPagamentoVm> Pagamentos);
public sealed record HistoricoContratoVm(Guid Id, string Numero, Guid PlanoId, decimal Valor,
    DateTime DataContratacao, DateTime? DataCancelamento);
public sealed record HistoricoFinanceiroVm(Guid BeneficiarioId,
    IReadOnlyList<HistoricoContratoVm> Contratos, IReadOnlyList<HistoricoParcelaVm> Parcelas);

public sealed class HistoricoFinanceiroService(IEntityRepository<Contrato> contratos,
    IEntityRepository<Mensalidade> mensalidades, IEntityRepository<Pagamento> pagamentos)
{
    public async Task<HistoricoFinanceiroVm> ConsultarAsync(Guid beneficiarioId,
        DateTime inicio, DateTime fim, DateTime hoje, CancellationToken ct)
    {
        if (beneficiarioId == Guid.Empty || inicio == default || hoje == default ||
            fim.Date < inicio.Date || (fim.Date - inicio.Date).TotalDays > 366)
            throw new ServiceException(ServiceError.Validation, "Filtros invalidos.");
        var vinculos = await contratos.ListarAsync(x => x.BeneficiarioId == beneficiarioId, ct);
        var parcelas = await mensalidades.ListarAsync(x => x.Contrato.BeneficiarioId == beneficiarioId &&
            x.DataVencimento >= inicio.Date && x.DataVencimento <= fim.Date, ct);
        var resultado = new List<HistoricoParcelaVm>();
        foreach (var lote in parcelas.Chunk(500))
        {
            ct.ThrowIfCancellationRequested();
            var ids = lote.Select(x => x.Id).ToArray();
            var baixas = (await pagamentos.ListarAsync(x => ids.Contains(x.MensalidadeId), ct))
                .ToLookup(x => x.MensalidadeId);
            foreach (var x in lote)
            {
                var historico = baixas[x.Id].OrderBy(p => p.RegistradoEmUtc).ThenBy(p => p.Id)
                    .Select(p => new HistoricoPagamentoVm(p.Id, p.Valor, p.DataPagamento,
                        p.FormaPagamento, p.Observacao, p.RegistradoPorId, p.RegistradoEmUtc,
                        p.EstornadoPorId, p.EstornadoEmUtc, p.MotivoEstorno)).ToArray();
                resultado.Add(new(x.Id, x.ContratoId, x.NumeroParcela, x.Competencia,
                    x.DataVencimento, RegraFinanceira.Avaliar(x, baixas[x.Id], hoje),
                    x.DataCancelamento, x.CanceladoPorId, x.CanceladoEmUtc, x.MotivoCancelamento, historico));
            }
        }
        return new(beneficiarioId, vinculos.OrderBy(x => x.DataContratacao).ThenBy(x => x.Id)
            .Select(x => new HistoricoContratoVm(x.Id, x.Numero, x.PlanoId, x.Valor,
                x.DataContratacao, x.DataCancelamento)).ToArray(),
            resultado.OrderBy(x => x.Vencimento).ThenBy(x => x.Id).ToArray());
    }
}
