using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Services;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

public sealed record MensalidadeConsultaVm(Guid Id, Guid ContratoId, string NumeroContrato,
    Guid BeneficiarioId, string Beneficiario, int Parcela, DateTime Competencia,
    DateTime Vencimento, decimal Valor, decimal Recebido, decimal Saldo, StatusPagamento Situacao);

// Consulta interna; autorizacao e escopo do beneficiario devem ser impostos pelo endpoint.
public sealed class ConsultaMensalidadeService(
    IEntityRepository<Mensalidade> mensalidades,
    IEntityRepository<Pagamento> pagamentos, IEntityRepository<AsaasBaixaFinanceira>? asaasBaixas = null)
{
    public async Task<IReadOnlyList<MensalidadeConsultaVm>> ConsultarAsync(
        DateTime inicio, DateTime fim, DateTime hoje, Guid? beneficiarioId,
        StatusPagamento? situacao, CancellationToken ct)
    {
        if (inicio == default || fim.Date < inicio.Date || hoje == default ||
            (fim.Date - inicio.Date).TotalDays > 366 || beneficiarioId == Guid.Empty ||
            (situacao.HasValue && !Enum.IsDefined(situacao.Value)))
            throw new ServiceException(ServiceError.Validation, "Filtros invalidos.");
        var itens = await mensalidades.ListarAsync(x => x.DataVencimento >= inicio.Date &&
            x.DataVencimento <= fim.Date &&
            (!beneficiarioId.HasValue || x.Contrato.BeneficiarioId == beneficiarioId.Value),
            ct, x => x.Contrato, x => x.Contrato.Beneficiario);
        var resultado = new List<MensalidadeConsultaVm>();
        foreach (var lote in itens.Chunk(500))
        {
            ct.ThrowIfCancellationRequested();
            var ids = lote.Select(x => x.Id).ToArray();
            var baixas = (await pagamentos.ListarAsync(x => ids.Contains(x.MensalidadeId), ct))
                .ToLookup(x => x.MensalidadeId);
            var externas = (asaasBaixas is null ? new List<AsaasBaixaFinanceira>() :
                await asaasBaixas.ListarAsync(x => x.MensalidadeId.HasValue && ids.Contains(x.MensalidadeId.Value), ct))
                .ToLookup(x => x.MensalidadeId);
            foreach (var item in lote)
            {
                var resumo = RegraFinanceira.Avaliar(item, baixas[item.Id], hoje, externas[item.Id]);
                if (situacao.HasValue && resumo.Situacao != situacao.Value) continue;
                resultado.Add(new(item.Id, item.ContratoId, item.Contrato.Numero,
                    item.Contrato.BeneficiarioId, item.Contrato.Beneficiario.Nome,
                    item.NumeroParcela, item.Competencia, item.DataVencimento,
                    resumo.Valor, resumo.Recebido, resumo.Saldo, resumo.Situacao));
            }
        }
        return resultado.OrderBy(x => x.Vencimento).ThenBy(x => x.NumeroContrato)
            .ThenBy(x => x.Parcela).ThenBy(x => x.Id).ToArray();
    }
}
