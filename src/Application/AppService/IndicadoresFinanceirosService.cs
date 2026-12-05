using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Domain.Services;

namespace PVHSAUDE.Application.AppService;

public sealed record IndicadoresFinanceirosVm(decimal ValorCobrancas, decimal Recebido,
    decimal Saldo, decimal SaldoVencido, int CobrancasCanceladas, int PagamentosEstornados,
    int BeneficiariosComCobrancas, int BeneficiariosInadimplentes, decimal TaxaInadimplencia);

public sealed class IndicadoresFinanceirosService(IEntityRepository<Mensalidade> mensalidades,
    IEntityRepository<Pagamento> pagamentos, IEntityRepository<AsaasBaixaFinanceira>? asaasBaixas = null)
{
    public async Task<IndicadoresFinanceirosVm> ConsultarAsync(DateTime inicio, DateTime fim,
        DateTime hoje, CancellationToken ct)
    {
        if (inicio == default || hoje == default || fim.Date < inicio.Date ||
            (fim.Date - inicio.Date).TotalDays > 366)
            throw new ServiceException(ServiceError.Validation, "Filtros invalidos.");
        var itens = await mensalidades.ListarAsync(x => x.DataVencimento >= inicio.Date &&
            x.DataVencimento <= fim.Date, ct, x => x.Contrato);
        decimal valor = 0, recebido = 0, saldo = 0, vencido = 0;
        int canceladas = 0, estornos = 0;
        var titulares = new HashSet<Guid>();
        var inadimplentes = new HashSet<Guid>();
        foreach (var lote in itens.Chunk(500))
        {
            ct.ThrowIfCancellationRequested();
            var ids = lote.Select(x => x.Id).ToArray();
            var baixas = (await pagamentos.ListarAsync(x => ids.Contains(x.MensalidadeId), ct))
                .ToLookup(x => x.MensalidadeId);
            var externas = (asaasBaixas is null ? new List<AsaasBaixaFinanceira>() :
                await asaasBaixas.ListarAsync(x => x.MensalidadeId.HasValue && ids.Contains(x.MensalidadeId.Value), ct))
                .ToLookup(x => x.MensalidadeId);
            foreach (var x in lote)
            {
                var resumo = RegraFinanceira.Avaliar(x, baixas[x.Id], hoje, externas[x.Id]);
                estornos += baixas[x.Id].Count(p => p.EstornadoEmUtc != null) + externas[x.Id].Count(p => p.EstornadoEmUtc != null);
                if (resumo.Situacao == StatusPagamento.Cancelado) { canceladas++; continue; }
                valor += resumo.Valor;
                recebido += resumo.Recebido;
                saldo += resumo.Saldo;
                if (resumo.Situacao == StatusPagamento.Vencido) vencido += resumo.Saldo;
                if (x.Contrato.DataCancelamento != null) continue;
                titulares.Add(x.Contrato.BeneficiarioId);
                if (resumo.Situacao == StatusPagamento.Vencido)
                    inadimplentes.Add(x.Contrato.BeneficiarioId);
            }
        }
        return new(valor, recebido, saldo, vencido, canceladas, estornos,
            titulares.Count, inadimplentes.Count,
            titulares.Count == 0 ? 0 : decimal.Round(100m * inadimplentes.Count / titulares.Count, 2));
    }
}
