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
                x.EventoEstornoId, x.EventoChargebackId,
                x.VencimentoConferido, x.StatusRemotoConferido, x.ConferidoEmUtc})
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
        var agora = DateTime.UtcNow;
        // dueDate e uma data civil; usar o calendario de Porto Velho (UTC-4),
        // evitando sinalizacao antecipada de atraso no fim do dia local.
        var hojeLocal = TimeZoneInfo.ConvertTimeFromUtc(agora,
            TimeZoneInfo.FindSystemTimeZoneById("America/Porto_Velho")).Date;
        var vencidasConferidas = naoConfiavel ? 0 : parcelas.Count(x =>
            x.Estado == "Pendente" &&
            x.VencimentoConferido.HasValue &&
            x.VencimentoConferido.Value.Date < hojeLocal &&
            x.StatusRemotoConferido == "OVERDUE" &&
            x.ConferidoEmUtc.HasValue &&
            x.ConferidoEmUtc.Value <= agora &&
            agora - x.ConferidoEmUtc.Value <= TimeSpan.FromHours(24));
        var estado = naoConfiavel ? "RevisaoDeIntegridade" :
            disputa ? "BloqueioPreventivoSugeridoChargeback" :
            estorno ? "BloqueioPreventivoSugeridoEstorno" :
            previa.TodasRecebidas ? "QuitacaoSobRevisao" :
            vencidasConferidas > 0 ? "AtrasoConferidoSobRevisao" :
            recebidoParcial ? "PagamentoParcialSobRevisao" :
            temPendentes ? "ParcelasPendentesSemProvaDeAtraso" :
            "RevisaoManual";

        // Exige simultaneamente data individual, status OVERDUE autenticado
        // e conferido nas ultimas 24h. Nunca bloqueia automaticamente.
        bool atrasoComprovado = vencidasConferidas > 0;
        const bool suspenderAutomaticamente = false;
        const bool reativarAutomaticamente = false;
        return new AsaasParcelasRiscoCarteirinhaVm(
            vinculoId, estado, previa.ParcelasRecebidas,
            previa.ParcelasEstornadas, previa.ParcelasEmChargeback,
            previa.ValorRecebido, previa.ValorTotal, atrasoComprovado,
            suspenderAutomaticamente, reativarAutomaticamente,
            previa.LiberacaoAutomaticaAutorizada,
            "Previa informativa; decisao exige politica financeira aprovada e "
              + "conciliacao Asaas autenticada.", historicoDisputa,
            vencidasConferidas);
    }
}
public sealed record AsaasParcelasRiscoCarteirinhaVm(
    Guid VinculoId, string Classificacao,
    int ParcelasRecebidas, int ParcelasEstornadas, int ParcelasEmChargeback,
    decimal ValorRecebido, decimal ValorTotal, bool AtrasoComprovado,
    bool SuspensaoAutomaticaAutorizada, bool ReativacaoAutomaticaAutorizada,
    bool LiberacaoAutomaticaAutorizada, string Observacao,
    int ParcelasComHistoricoChargeback = 0,
    int ParcelasComAtrasoConferido = 0);
