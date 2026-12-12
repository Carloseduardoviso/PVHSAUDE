using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Reprocessamento manual, limitado e exclusivamente Sandbox.
/// Sem endpoint, worker, agendamento nem liberacao financeira automatica.
/// </summary>
public sealed class AsaasParcelasPendenciasService(
    Context db, AsaasParcelasConciliador conciliador, IConfiguration config)
{
    public async Task<AsaasParcelasPendenciasResultado> ReprocessarAsync(
        Guid vinculoId, CancellationToken ct)
    {
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            config["Asaas:Environment"] != "Sandbox" ||
            !config.GetValue<bool>("Asaas:SandboxWebhooksEnabled") ||
            !config.GetValue<bool>("Asaas:Parcelamento:ReprocessamentoSandboxEnabled") ||
            !AsaasApiRequestPolicy.TemChaveSandbox(config))
            throw new InvalidOperationException("Reprocessamento manual de parcelas desabilitado.");
        if (vinculoId == Guid.Empty) throw new ArgumentException("Vinculo invalido.");

        var reserva = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == vinculoId, ct)
            ?? throw new InvalidOperationException("Reserva nao encontrada.");
        reserva.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (reserva.QuantidadeParcelas is < 2 or > 12 ||
            reserva.Estado != "Criada" ||
            string.IsNullOrWhiteSpace(reserva.ParcelamentoAsaasId))
            throw new InvalidOperationException("Grupo parcelado nao esta conciliado.");

        var parcelas = await db.AsaasParcelas.AsNoTracking()
            .Where(x => x.AsaasCobrancaVinculoId == vinculoId &&
                x.ParcelamentoAsaasId == reserva.ParcelamentoAsaasId)
            .Select(x => new { x.PagamentoAsaasId, x.Numero, x.Valor }).ToArrayAsync(ct);
        if (parcelas.Length != reserva.QuantidadeParcelas ||
            parcelas.Select(x => x.PagamentoAsaasId).Distinct().Count() != parcelas.Length ||
            parcelas.Select(x => x.Numero).Distinct().Count() != parcelas.Length ||
            parcelas.Sum(x => x.Valor) != reserva.Valor ||
            !Enumerable.Range(1, parcelas.Length).All(n => parcelas.Any(x => x.Numero == n)))
            throw new InvalidOperationException("Ledger incompleto: sincronize o grupo antes de reprocessar eventos.");
        var ids = parcelas.Select(x => x.PagamentoAsaasId).ToArray();

        // Limite fixo por invocacao: pendencias nao conciliaveis continuam pendentes,
        // sem tentativa de processamento financeiro nem reenvio de pagamentos.
        var eventos = await db.AsaasEventos.AsNoTracking()
            .Where(x => x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
                x.ProcessadoEmUtc == null && ids.Contains(x.CobrancaAsaasId))
            .OrderBy(x => x.RecebidoEmUtc).ThenBy(x => x.EventoId)
            .Select(x => new { x.EventoId, x.Tipo }).Take(26).ToArrayAsync(ct);
        int processados = 0, pendentes = 0;
        foreach (var item in eventos.Take(25))
        {
            if (!AsaasParcelasEventoPolicy.Suportado(item.Tipo))
            {
                pendentes++;
                continue;
            }
            if (await conciliador.ConciliarAsync(item.EventoId, ct))
                processados++;
            else
                pendentes++;
        }
        return new AsaasParcelasPendenciasResultado(
            Math.Min(eventos.Length, 25), processados, pendentes, eventos.Length > 25);
    }
}

public sealed record AsaasParcelasPendenciasResultado(
    int Analisados, int Conciliados, int PermaneceramPendentes, bool HaMaisPendencias);
