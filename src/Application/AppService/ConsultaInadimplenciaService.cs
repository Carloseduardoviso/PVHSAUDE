using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Domain.Services;

namespace PVHSAUDE.Application.AppService;

public sealed record BeneficiarioInadimplenciaVm(Guid BeneficiarioId, string Beneficiario,
    int QuantidadeVencidas, decimal SaldoVencido, DateTime PrimeiroVencimento,
    int MaiorAtrasoDias);

public sealed class ConsultaInadimplenciaService(
    IEntityRepository<Mensalidade> mensalidades,
    IEntityRepository<Pagamento> pagamentos, IEntityRepository<AsaasBaixaFinanceira>? asaasBaixas = null)
{
    // Consulta um unico retrato financeiro; nao altera carteirinhas ou beneficiarios.
    public async Task<IReadOnlyList<BeneficiarioInadimplenciaVm>> ConsultarAsync(
        DateTime hoje, Guid? beneficiarioId, CancellationToken ct)
    {
        if (hoje == default || beneficiarioId == Guid.Empty)
            throw new ServiceException(ServiceError.Validation, "Filtros invalidos.");

        var data = hoje.Date;
        var vencidas = await mensalidades.ListarAsync(x =>
            x.DataVencimento < data && x.DataCancelamento == null &&
            x.Contrato.DataCancelamento == null && x.Valor > 0 &&
            (!beneficiarioId.HasValue || x.Contrato.BeneficiarioId == beneficiarioId.Value),
            ct, x => x.Contrato, x => x.Contrato.Beneficiario);

        var pendencias = new List<(Guid BeneficiarioId, string Nome, DateTime Vencimento, decimal Saldo)>();
        foreach (var lote in vencidas.Chunk(500))
        {
            ct.ThrowIfCancellationRequested();
            var ids = lote.Select(x => x.Id).ToArray();
            var baixas = (await pagamentos.ListarAsync(x => ids.Contains(x.MensalidadeId), ct))
                .ToLookup(x => x.MensalidadeId);
            var externas = (asaasBaixas is null ? new List<AsaasBaixaFinanceira>() :
                await asaasBaixas.ListarAsync(x => x.MensalidadeId.HasValue && ids.Contains(x.MensalidadeId.Value), ct))
                .ToLookup(x => x.MensalidadeId);
            foreach (var mensalidade in lote)
            {
                var resumo = RegraFinanceira.Avaliar(mensalidade, baixas[mensalidade.Id], data, externas[mensalidade.Id]);
                if (resumo.Situacao != StatusPagamento.Vencido || resumo.Saldo <= 0) continue;
                pendencias.Add((mensalidade.Contrato.BeneficiarioId,
                    mensalidade.Contrato.Beneficiario.Nome, mensalidade.DataVencimento.Date, resumo.Saldo));
            }
        }

        return pendencias.GroupBy(x => x.BeneficiarioId)
            .Select(g => new BeneficiarioInadimplenciaVm(g.Key, g.First().Nome, g.Count(),
                g.Sum(x => x.Saldo), g.Min(x => x.Vencimento),
                (data - g.Min(x => x.Vencimento)).Days))
            .OrderByDescending(x => x.MaiorAtrasoDias)
            .ThenBy(x => x.Beneficiario)
            .ThenBy(x => x.BeneficiarioId)
            .ToArray();
    }
    public async Task<bool> PossuiPendenciaAsync(Guid beneficiarioId, DateTime hoje, CancellationToken ct)
    {
        if (beneficiarioId == Guid.Empty || hoje == default)
            throw new ServiceException(ServiceError.Validation, "Filtros invalidos.");
        var data = hoje.Date;
        var vencidas = await mensalidades.ListarAsync(x =>
            x.Contrato.BeneficiarioId == beneficiarioId &&
            x.Contrato.DataCancelamento == null && x.DataCancelamento == null &&
            x.DataVencimento < data && x.Valor > 0, ct);
        foreach (var lote in vencidas.Chunk(500))
        {
            ct.ThrowIfCancellationRequested();
            var ids = lote.Select(x => x.Id).ToArray();
            var baixas = (await pagamentos.ListarAsync(x => ids.Contains(x.MensalidadeId), ct))
                .ToLookup(x => x.MensalidadeId);
            var externas = (asaasBaixas is null ? new List<AsaasBaixaFinanceira>() :
                await asaasBaixas.ListarAsync(x => x.MensalidadeId.HasValue && ids.Contains(x.MensalidadeId.Value), ct))
                .ToLookup(x => x.MensalidadeId);
            if (lote.Any(x => RegraFinanceira.Avaliar(x, baixas[x.Id], data, externas[x.Id]).Saldo > 0))
                return true;
        }
        return false;
    }

}
