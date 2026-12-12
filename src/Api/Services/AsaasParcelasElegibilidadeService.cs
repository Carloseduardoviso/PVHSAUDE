using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Avaliacao sem efeitos colaterais da elegibilidade financeira de uma adesao parcelada.
/// Nao quita adesao, nao cria contrato e nao ativa/suspende carteirinha.
/// </summary>
public sealed class AsaasParcelasElegibilidadeService(Context db, IConfiguration cfg)
{
    public bool Habilitado =>
        cfg.GetValue<bool>("Asaas:Enabled") &&
        cfg["Asaas:Environment"] == "Sandbox" &&
        cfg.GetValue<bool>("Asaas:Parcelamento:EligibilityPreviewSandboxEnabled");

    public async Task<AsaasParcelasElegibilidadeVm> AvaliarAsync(
        Guid vinculoId, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Avaliacao de elegibilidade Sandbox desabilitada.");
        if (vinculoId == Guid.Empty) throw new ArgumentException("Vinculo invalido.");

        var cobranca = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == vinculoId, ct)
            ?? throw new InvalidOperationException("Vinculo nao localizado.");
        cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (cobranca.IntencaoVendaId is not Guid idIntencao ||
            cobranca.QuantidadeParcelas is < 2 or > 12 ||
            cobranca.Meio != "CREDIT_CARD" ||
            cobranca.Estado != "Criada" ||
            string.IsNullOrWhiteSpace(cobranca.ParcelamentoAsaasId) ||
            string.IsNullOrWhiteSpace(cobranca.CobrancaAsaasId) ||
            string.IsNullOrWhiteSpace(cobranca.VersaoPoliticaParcelamento))
            throw new InvalidOperationException("Vinculo de parcelamento nao elegivel.");

        var intencao = await db.IntencoesVenda.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == idIntencao, ct)
            ?? throw new InvalidOperationException("Adesao nao localizada.");
        var parcelas = await db.AsaasParcelas.AsNoTracking()
            .Where(x => x.AsaasCobrancaVinculoId == vinculoId &&
                x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
                x.ParcelamentoAsaasId == cobranca.ParcelamentoAsaasId)
            .Select(x => new
            {
                x.Numero, x.Valor, x.Estado, x.PagamentoAsaasId,
                x.EventoConfirmacaoId, x.EventoEstornoId, x.EventoChargebackId
            }).ToArrayAsync(ct);

        int recebidas = parcelas.Count(x => x.Estado == "Recebida");
        int estornadas = parcelas.Count(x => x.Estado == "Estornada");
        int disputadas = parcelas.Count(x => x.Estado == "Chargeback");
        decimal valorRecebido = parcelas.Where(x => x.Estado == "Recebida")
            .Sum(x => x.Valor);

        var sequenciaCorreta = parcelas.Length == cobranca.QuantidadeParcelas &&
            parcelas.Select(x => x.Numero).Distinct().Count() == parcelas.Length &&
            parcelas.Select(x => x.PagamentoAsaasId).Distinct().Count() == parcelas.Length &&
            Enumerable.Range(1, cobranca.QuantidadeParcelas)
                .All(n => parcelas.Any(x => x.Numero == n));
        var grupoIntegro = sequenciaCorreta &&
            parcelas.All(x => x.Valor > 0m &&
                decimal.Round(x.Valor, 2) == x.Valor &&
                !string.IsNullOrWhiteSpace(x.PagamentoAsaasId)) &&
            parcelas.Sum(x => x.Valor) == cobranca.Valor &&
            cobranca.Valor >= cobranca.ValorOriginal &&
            intencao.ValorTotal == cobranca.ValorOriginal;
        var eventosIntegro = grupoIntegro &&
            parcelas.All(x => x.Estado switch
            {
                "Recebida" => !string.IsNullOrWhiteSpace(x.EventoConfirmacaoId) &&
                    string.IsNullOrWhiteSpace(x.EventoEstornoId) &&
                    string.IsNullOrWhiteSpace(x.EventoChargebackId),
                // Estorno remoto autenticado pode preceder a confirmacao
                // e tambem concluir chargeback; preservar ambas as provas.
                "Estornada" => !string.IsNullOrWhiteSpace(x.EventoEstornoId),
                "Chargeback" => !string.IsNullOrWhiteSpace(x.EventoChargebackId),
                "Pendente" => string.IsNullOrWhiteSpace(x.EventoConfirmacaoId) &&
                    string.IsNullOrWhiteSpace(x.EventoEstornoId) &&
                    string.IsNullOrWhiteSpace(x.EventoChargebackId),
                _ => false
            });
        var integral = eventosIntegro && recebidas == cobranca.QuantidadeParcelas &&
            estornadas == 0 && disputadas == 0 &&
            valorRecebido == cobranca.Valor;

        // Como nao ha decisao comercial aprovada de liberacao por quitacao integral,
        // sequer o pagamento completo autoriza acionar a carteira por este servico.
        const bool liberacaoAutomatica = false;
        string motivo = !grupoIntegro ? "LedgerIncompletoOuDivergente" :
            !eventosIntegro ? "EventosInconsistentes" :
            disputadas > 0 ? "Chargeback" :
            estornadas > 0 ? "Estorno" :
            intencao.Status != StatusIntencaoVenda.AguardandoPagamento
                ? "AdesaoForaDaEtapaDePagamento" :
            !integral ? "PagamentoParcialOuPendente" :
            "QuitacaoAguardandoPoliticaAprovada";

        return new AsaasParcelasElegibilidadeVm(vinculoId,
            cobranca.QuantidadeParcelas, recebidas, estornadas, disputadas,
            cobranca.Valor, valorRecebido, grupoIntegro, eventosIntegro, integral,
            liberacaoAutomatica, motivo);
    }
}
public sealed record AsaasParcelasElegibilidadeVm(
    Guid VinculoId, int QuantidadeParcelas, int ParcelasRecebidas,
    int ParcelasEstornadas, int ParcelasEmChargeback, decimal ValorTotal,
    decimal ValorRecebido, bool LedgerIntegro, bool EventosIntegro,
    bool TodasRecebidas, bool LiberacaoAutomaticaAutorizada, string Motivo);
