using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Consulta administrativa de um agrupamento de parcelas ja vinculado.
/// Nunca retorna dados pessoais, tokens ou payloads Asaas.
/// </summary>
public sealed class AsaasParcelasPainelConsultaService(Context db, IConfiguration cfg)
{
    public bool Habilitado =>
        cfg.GetValue<bool>("Asaas:Enabled") &&
        cfg["Asaas:Environment"] == "Sandbox" &&
        cfg.GetValue<bool>("Asaas:Sandbox:AdminInstallmentReadEnabled");

    public async Task<AsaasParcelasPainelDetalheVm?> ConsultarAsync(Guid vinculoId, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Consulta administrativa de parcelas desabilitada.");
        if (vinculoId == Guid.Empty)
            throw new ArgumentException("Identificador de agrupamento invalido.");

        var cobranca = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == vinculoId &&
                x.AmbienteAsaas == "Sandbox" && x.Meio == "CREDIT_CARD" &&
                x.QuantidadeParcelas > 1 && x.ParcelamentoAsaasId != null, ct);
        if (cobranca is null) return null;
        var parcelas = await db.AsaasParcelas.AsNoTracking()
            .Where(x => x.AsaasCobrancaVinculoId == vinculoId &&
                x.AmbienteAsaas == "Sandbox" &&
                x.ParcelamentoAsaasId == cobranca.ParcelamentoAsaasId)
            .OrderBy(x => x.Numero)
            .Select(x => new AsaasParcelaPainelVm(x.Numero, x.Valor, x.Estado,
                x.CriadoEmUtc, x.ConfirmadoEmUtc, x.EstornadoEmUtc, x.ChargebackEmUtc))
            .ToArrayAsync(ct);
        var recebidas = parcelas.Where(x => x.Estado == "Recebida").ToArray();
        var completo = parcelas.Length == cobranca.QuantidadeParcelas &&
            parcelas.Sum(x => x.Valor) == cobranca.Valor &&
            parcelas.Select(x => x.Numero).Distinct().Count() == parcelas.Length &&
            Enumerable.Range(1, parcelas.Length).All(n => parcelas.Any(x => x.Numero == n));
        return new AsaasParcelasPainelDetalheVm(cobranca.Id, cobranca.QuantidadeParcelas,
            cobranca.ValorOriginal, cobranca.Valor, cobranca.Estado,
            parcelas.Length, recebidas.Length, recebidas.Sum(x => x.Valor),
            parcelas.Count(x => x.Estado == "Estornada"),
            parcelas.Count(x => x.Estado == "Chargeback"),
            completo && recebidas.Length == parcelas.Length, completo,
            parcelas);
    }
}
public sealed record AsaasParcelaPainelVm(
    int Numero, decimal Valor, string Estado, DateTime CriadoEmUtc,
    DateTime? ConfirmadoEmUtc, DateTime? EstornadoEmUtc, DateTime? ChargebackEmUtc);
public sealed record AsaasParcelasPainelDetalheVm(
    Guid VinculoId, int QuantidadeParcelas, decimal ValorOriginal, decimal ValorTotal,
    string EstadoCobranca, int ParcelasRegistradas, int ParcelasRecebidas,
    decimal ValorRecebido, int ParcelasEstornadas, int ParcelasEmChargeback,
    bool TodasRecebidas, bool LedgerCompleto,
    IReadOnlyList<AsaasParcelaPainelVm> Parcelas);
