using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Simulacao de risco do parcelamento, sem alterar contrato, adesao,
/// beneficiario ou carteirinha. Atraso requer evidencias de vencimento de
/// cada parcela; o vencimento da primeira cobranca nao prova os demais.
/// </summary>
public sealed class AsaasParcelasRiscoCarteirinhaService(
    Context db, IConfiguration cfg, AsaasParcelasElegibilidadeService elegibilidade)
{
    public bool Habilitado => elegibilidade.Habilitado &&
        cfg.GetValue<bool>("Asaas:Parcelamento:CardRiskPreviewSandboxEnabled");

    public async Task<AsaasParcelasRiscoCarteirinhaVm> AvaliarAsync(
        Guid vinculoId, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Previa de risco Sandbox desabilitada.");
        if (vinculoId == Guid.Empty) throw new ArgumentException("Vinculo invalido.");

        var previa = await elegibilidade.AvaliarAsync(vinculoId, ct);
        var vinculo = await db.AsaasCobrancas.AsNoTracking()
            .SingleAsync(x => x.Id == vinculoId &&
                x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox, ct);
        var parcelas = await db.AsaasParcelas.AsNoTracking()
            .Where(x => x.AsaasCobrancaVinculoId == vinculoId &&
                x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
                x.ParcelamentoAsaasId == vinculo.ParcelamentoAsaasId)
            .Select(x => new {x.Estado, x.Valor, x.EventoConfirmacaoId,
                x.EventoEstornoId, x.EventoChargebackId})
            .ToArrayAsync(ct);

        // A conclusao do chargeback como REFUNDED muda o estado final
        // para Estornada, mas nao apaga a existencia da disputa anterior.
        var historicoDisputa = parcelas.Count(x =>
            !string.IsNullOrWhiteSpace(x.EventoChargebackId));
        var disputa = previa.ParcelasEmChargeback > 0 || historicoDisputa > 0;
        var estorno = previa.ParcelasEstornadas > 0;
        var recebidoParcial = previa.ParcelasRecebidas is > 0 &&
            !previa.TodasRecebidas;
        var temPendentes = parcelas.Any(x => x.Estado == "Pendente");
        var naoConfiavel = !previa.LedgerIntegro || !previa.EventosIntegro;
        var estado = naoConfiavel ? "RevisaoDeIntegridade" :
            disputa ? "BloqueioPreventivoSugeridoChargeback" :
            estorno ? "BloqueioPreventivoSugeridoEstorno" :
            previa.TodasRecebidas ? "QuitacaoSobRevisao" :
            recebidoParcial ? "PagamentoParcialSobRevisao" :
            temPendentes ? "ParcelasPendentesSemProvaDeAtraso" :
            "RevisaoManual";

        // Nao basta comparar com vencimento da primeira cobranca. A data de
        // cada parcela deve vir de fonte Asaas autenticada e persistida.
        const bool atrasoComprovado = false;
        const bool suspenderAutomaticamente = false;
        const bool reativarAutomaticamente = false;
        return new AsaasParcelasRiscoCarteirinhaVm(
            vinculoId, estado, previa.ParcelasRecebidas,
            previa.ParcelasEstornadas, previa.ParcelasEmChargeback,
            previa.ValorRecebido, previa.ValorTotal, atrasoComprovado,
            suspenderAutomaticamente, reativarAutomaticamente,
            previa.LiberacaoAutomaticaAutorizada,
            "Previa informativa; decisao exige politica financeira aprovada e "
              + "conciliacao Asaas autenticada.", historicoDisputa);
    }
}
public sealed record AsaasParcelasRiscoCarteirinhaVm(
    Guid VinculoId, string Classificacao,
    int ParcelasRecebidas, int ParcelasEstornadas, int ParcelasEmChargeback,
    decimal ValorRecebido, decimal ValorTotal, bool AtrasoComprovado,
    bool SuspensaoAutomaticaAutorizada, bool ReativacaoAutomaticaAutorizada,
    bool LiberacaoAutomaticaAutorizada, string Observacao,
    int ParcelasComHistoricoChargeback = 0);
