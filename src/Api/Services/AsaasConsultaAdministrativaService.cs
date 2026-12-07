using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;

namespace PVHSAUDE.Api.Services;

/// <summary>Consulta local, sem chamadas a API do Asaas e sem alteracoes financeiras.</summary>
public sealed record AsaasCobrancaAdminVm(
    Guid Id, Guid MensalidadeId, int Parcela, string NumeroContrato,
    string? CobrancaAsaasId, string ReferenciaExterna, string Estado,
    string Meio, decimal Valor, DateTime Vencimento,
    bool Confirmado, DateTime? ConfirmadoEmUtc, bool Estornado,
    DateTime? EstornadoEmUtc, string? EventoConfirmacaoId, string? EventoEstornoId,
    AsaasDiagnosticoFinanceiroVm? Diagnostico = null);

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
        if (dados.Count == 0) return dados;

        // Leituras em lote e somente do mesmo titular; diagnostico nunca altera o banco.
        var ids = dados.Select(x => x.MensalidadeId).Distinct().ToArray();
        var origens = await db.Mensalidades.AsNoTracking()
            .Where(x => ids.Contains(x.Id) && x.Contrato.BeneficiarioId == beneficiarioId)
            .Select(x => new { x.Id, x.Valor, x.DataVencimento })
            .ToListAsync(ct);
        var mensalidades = origens.ToDictionary(x => x.Id);
        var recebimentos = await db.Pagamentos.AsNoTracking()
            .Where(x => ids.Contains(x.MensalidadeId) && x.Mensalidade.Contrato.BeneficiarioId == beneficiarioId &&
                x.EstornadoEmUtc == null)
            .GroupBy(x => x.MensalidadeId)
            .Select(g => new { Id = g.Key, Valor = g.Sum(x => x.Valor) })
            .ToListAsync(ct);
        var manuais = recebimentos.ToDictionary(x => x.Id, x => x.Valor);
        var vinculos = dados.Select(x => x.Id).ToArray();
        var baixas = await db.AsaasBaixas.AsNoTracking()
            .Where(x => vinculos.Contains(x.AsaasCobrancaVinculoId) &&
                x.MensalidadeId.HasValue && ids.Contains(x.MensalidadeId.Value))
            .Select(x => new { x.AsaasCobrancaVinculoId, x.CobrancaAsaasId, x.Valor })
            .ToListAsync(ct);
        var baixasPorVinculo = baixas.ToDictionary(x => x.AsaasCobrancaVinculoId);
        return dados.Select(x =>
        {
            var origem = mensalidades[x.MensalidadeId];
            baixasPorVinculo.TryGetValue(x.Id, out var baixa);
            var diagnostico = AsaasDiagnosticoFinanceiro.Avaliar(
                x.Estado, x.CobrancaAsaasId, x.Valor, origem.Valor,
                x.Vencimento, origem.DataVencimento, x.Confirmado,
                baixa?.Valor, baixa?.CobrancaAsaasId, x.ConfirmadoEmUtc,
                x.EstornadoEmUtc, x.EventoConfirmacaoId, x.EventoEstornoId,
                manuais.GetValueOrDefault(x.MensalidadeId));
            return x with { Diagnostico = diagnostico };
        }).ToArray();
    }
}
