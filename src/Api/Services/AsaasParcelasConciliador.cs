using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Reconcilia webhooks individuais de um parcelamento por GET autenticado.
/// Sem rota pública ou worker nesta fase. Nunca libera carteirinha nem baixa adesão.
/// </summary>
public sealed class AsaasParcelasConciliador(
    Context db, AsaasSandboxOperacoesClient asaas, IConfiguration config)
{
    public async Task<bool> ConciliarAsync(string eventoId, CancellationToken ct)
    {
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            config["Asaas:Environment"] != "Sandbox" ||
            !config.GetValue<bool>("Asaas:SandboxWebhooksEnabled") ||
            !AsaasApiRequestPolicy.TemChaveSandbox(config))
            throw new InvalidOperationException("Conciliacao de parcelas Sandbox desabilitada.");
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150)
            throw new ArgumentException("Evento invalido.");

        var recebido = await db.AsaasEventos.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EventoId == eventoId, ct)
            ?? throw new InvalidOperationException("Evento nao registrado.");
        recebido.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (recebido.ProcessadoEmUtc.HasValue) return false;
        if (!AsaasParcelasEventoPolicy.Suportado(recebido.Tipo)) return false;

        var parcela = await db.AsaasParcelas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.PagamentoAsaasId == recebido.CobrancaAsaasId, ct);
        if (parcela is null) return false;
        parcela.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        var reserva = await db.AsaasCobrancas.AsNoTracking().SingleAsync(
            x => x.Id == parcela.AsaasCobrancaVinculoId, ct);
        reserva.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (reserva.Estado != "Criada" || reserva.QuantidadeParcelas <= 1 ||
            reserva.ParcelamentoAsaasId != parcela.ParcelamentoAsaasId ||
            reserva.Meio != "CREDIT_CARD" ||
            reserva.IntencaoVendaId is not Guid intencaoId)
            return false;
        var clienteId = await db.AsaasClientes.AsNoTracking()
            .Where(x => x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
                x.IntencaoVendaId == intencaoId && x.BeneficiarioId == null)
            .Select(x => x.ClienteAsaasId).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(clienteId)) return false;
        var remoto = await asaas.ConsultarParcelaAsync(parcela.PagamentoAsaasId, ct);
        if (remoto.Id != parcela.PagamentoAsaasId ||
            remoto.GrupoId != parcela.ParcelamentoAsaasId ||
            remoto.Numero != parcela.Numero || remoto.Valor != parcela.Valor ||
            remoto.ClienteId != clienteId || remoto.Meio != reserva.Meio ||
            remoto.ReferenciaExterna != reserva.ReferenciaExterna ||
            !AsaasParcelasEventoPolicy.Conciliavel(recebido.Tipo, remoto.Status))
            return false;

        // Mesmo bloqueio usado pelo ledger: evento + parcela persistidos atomicamente.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var recurso = "Asaas:Parcelas:" + reserva.Id.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50032, 'Bloqueio de conciliação indisponivel.', 1;", ct);
        var atual = await db.AsaasEventos.SingleAsync(x => x.EventoId == eventoId, ct);
        atual.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (atual.ProcessadoEmUtc.HasValue)
        {
            await tx.CommitAsync(ct);
            return false;
        }
        var parcelaAtual = await db.AsaasParcelas.SingleAsync(x => x.PagamentoAsaasId == recebido.CobrancaAsaasId, ct);
        parcelaAtual.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (parcelaAtual.AsaasCobrancaVinculoId != reserva.Id ||
            parcelaAtual.ParcelamentoAsaasId != remoto.GrupoId ||
            parcelaAtual.Numero != remoto.Numero || parcelaAtual.Valor != remoto.Valor)
            return false;
        // Dois eventos distintos podem confirmar o mesmo recebimento: CONFIRMED e RECEIVED.
        // Como a API autenticada e o ledger ja coincidem, consumimos o evento repetido
        // sem substituir o comprovante original nem aplicar a baixa novamente.
        AsaasParcelasEventoPolicy.Aplicar(parcelaAtual, atual.Tipo, atual.EventoId);
        atual.ConfirmarProcessamento();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}

public static class AsaasParcelasEventoPolicy
{
    public static bool Suportado(string tipo) => tipo is
        "PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED" or "PAYMENT_REFUNDED" or
        "PAYMENT_CHARGEBACK_REQUESTED" or "PAYMENT_CHARGEBACK_DISPUTE" or "PAYMENT_CHARGEBACK";

    public static bool Conciliavel(string tipo, string status) => tipo switch
    {
        "PAYMENT_RECEIVED" => status == "RECEIVED",
        "PAYMENT_CONFIRMED" => status is "CONFIRMED" or "RECEIVED",
        "PAYMENT_REFUNDED" => status == "REFUNDED",
        // Para disputas, o evento autenticado deve ser confirmado pelo status remoto.
        "PAYMENT_CHARGEBACK_REQUESTED" or "PAYMENT_CHARGEBACK_DISPUTE" or
            "PAYMENT_CHARGEBACK" => status is "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" or
                "AWAITING_CHARGEBACK_REVERSAL",
        _ => false
    };

    public static bool Aplicar(PVHSAUDE.Domain.Entities.AsaasParcelaControle parcela,
        string tipo, string eventoId)
    {
        var anterior = parcela.Estado;
        if (tipo is "PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED")
        {
            if (parcela.Estado == "Recebida") return false;
            parcela.Confirmar(eventoId);
        }
        else if (tipo == "PAYMENT_REFUNDED")
        {
            if (parcela.Estado == "Estornada") return false;
            parcela.Estornar(eventoId);
        }
        else if (tipo is "PAYMENT_CHARGEBACK_REQUESTED" or "PAYMENT_CHARGEBACK_DISPUTE" or
                 "PAYMENT_CHARGEBACK")
        {
            if (parcela.Estado == "Chargeback") return false;
            parcela.RegistrarChargeback(eventoId);
        }
        else return false;
        return parcela.Estado != anterior;
    }
}
