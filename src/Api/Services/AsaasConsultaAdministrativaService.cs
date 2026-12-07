using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;

namespace PVHSAUDE.Api.Services;

/// <summary>Consulta local, sem chamadas a API do Asaas e sem alteracoes financeiras.</summary>
public sealed record AsaasCobrancaAdminVm(
    Guid Id, Guid MensalidadeId, int Parcela, string NumeroContrato,
    string? CobrancaAsaasId, string ReferenciaExterna, string Estado,
    string Meio, decimal Valor, DateTime Vencimento,
    bool Confirmado, DateTime? ConfirmadoEmUtc, bool Estornado,
    DateTime? EstornadoEmUtc, string? EventoConfirmacaoId, string? EventoEstornoId);

public sealed class AsaasConsultaAdministrativaService(Context db)
{
    public async Task<IReadOnlyList<AsaasCobrancaAdminVm>> ConsultarAsync(
        Guid beneficiarioId, DateTime inicio, DateTime fim, CancellationToken ct)
    {
        if (beneficiarioId == Guid.Empty || inicio == default || fim == default ||
            fim.Date < inicio.Date || (fim.Date - inicio.Date).TotalDays > 366)
            throw new ArgumentException("Filtros de consulta Asaas invalidos.");

        // O filtro de titular e aplicado no SQL, antes da materializacao.
        var dados = await (from cobranca in db.AsaasCobrancas.AsNoTracking()
            join mensalidade in db.Mensalidades.AsNoTracking()
                on cobranca.MensalidadeId equals (Guid?)mensalidade.Id
            join contrato in db.Contratos.AsNoTracking()
                on mensalidade.ContratoId equals contrato.Id
            join baixa in db.AsaasBaixas.AsNoTracking()
                on cobranca.Id equals baixa.AsaasCobrancaVinculoId into grupoBaixas
            from baixa in grupoBaixas.DefaultIfEmpty()
            where contrato.BeneficiarioId == beneficiarioId &&
                mensalidade.DataVencimento >= inicio.Date && mensalidade.DataVencimento <= fim.Date
            orderby mensalidade.DataVencimento, mensalidade.NumeroParcela, cobranca.Id
            select new AsaasCobrancaAdminVm(
                cobranca.Id, mensalidade.Id, mensalidade.NumeroParcela, contrato.Numero,
                cobranca.CobrancaAsaasId, cobranca.ReferenciaExterna, cobranca.Estado,
                cobranca.Meio, cobranca.Valor, cobranca.Vencimento,
                baixa != null, baixa == null ? null : (DateTime?)baixa.ConfirmadoEmUtc,
                baixa != null && baixa.EstornadoEmUtc != null,
                baixa == null ? null : baixa.EstornadoEmUtc,
                baixa == null ? null : baixa.EventoConfirmacaoId,
                baixa == null ? null : baixa.EventoEstornoId))
            .Take(501).ToListAsync(ct);
        if (dados.Count > 500)
            throw new InvalidOperationException("Consulta excede 500 cobrancas; reduza o periodo.");
        return dados;
    }
}
