using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Ledger supervisionado de parcelas; nenhum endpoint/worker chama automaticamente.
/// Toda fonte de evento deve ser conciliada com a API Asaas previamente.
/// </summary>
public sealed class AsaasParcelasControleService(Context db)
{
    public async Task<int> RegistrarGrupoConferidoAsync(
        Guid vinculoId, IReadOnlyList<AsaasParcelaVerificada> parcelas, CancellationToken ct)
    {
        if (parcelas.Count is < 2 or > 12)
            throw new InvalidOperationException("Quantidade de parcelas invalida.");
        await using var tx = await BloquearAsync(vinculoId, ct);
        var cobranca = await db.AsaasCobrancas.SingleOrDefaultAsync(x => x.Id == vinculoId, ct)
            ?? throw new InvalidOperationException("Reserva nao localizada.");
        cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (cobranca.Estado != "Criada" || cobranca.QuantidadeParcelas != parcelas.Count ||
            string.IsNullOrWhiteSpace(cobranca.ParcelamentoAsaasId))
            throw new InvalidOperationException("Agrupamento nao foi confirmado.");
        if (parcelas.Sum(x => x.Valor) != cobranca.Valor ||
            parcelas.Select(x => x.Numero).Distinct().Count() != parcelas.Count ||
            parcelas.Select(x => x.PagamentoAsaasId).Distinct().Count() != parcelas.Count ||
            !Enumerable.Range(1, parcelas.Count).All(n => parcelas.Any(x => x.Numero == n)) ||
            parcelas.Any(x => x.Valor <= 0 || decimal.Round(x.Valor, 2) != x.Valor ||
                string.IsNullOrWhiteSpace(x.PagamentoAsaasId)))
            throw new InvalidOperationException("Agrupamento de parcelas divergente.");
        var existentes = await db.AsaasParcelas.Where(x => x.AsaasCobrancaVinculoId == vinculoId)
            .ToListAsync(ct);
        if (existentes.Count > 0)
        {
            if (existentes.Count != parcelas.Count ||
                parcelas.Any(x => !existentes.Any(y =>
                    x.Numero == y.Numero && x.Valor == y.Valor &&
                    x.PagamentoAsaasId == y.PagamentoAsaasId &&
                    y.ParcelamentoAsaasId == cobranca.ParcelamentoAsaasId)))
                throw new InvalidOperationException("Snapshot remoto diverge do ledger ja registrado.");
            await tx.CommitAsync(ct);
            return existentes.Count;
        }

        var todos = parcelas.Select(x => new AsaasParcelaControle(
            cobranca, x.PagamentoAsaasId, x.Numero, x.Valor)).ToArray();
        db.AsaasParcelas.AddRange(todos);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return todos.Length;
    }

    /// <summary>
    /// Mudanca de status apenas apos autenticacao + conciliacao independente do evento.
    /// O ledger nao realiza baixa financeira da adesao e nao cria beneficiario.
    /// </summary>
    public async Task<bool> AplicarEventoConferidoAsync(
        string pagamentoAsaasId, string eventoId, string tipo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pagamentoAsaasId) ||
            string.IsNullOrWhiteSpace(eventoId))
            throw new ArgumentException("Identificadores invalidos.");
        // Somente evento realmente recebido, com o mesmo pagamento Asaas,
        // e confirmado por um reconciliador autenticado pode chegar aqui.
        var evento = await db.AsaasEventos.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EventoId == eventoId, ct);
        if (evento is null || evento.ProcessadoEmUtc is null ||
            evento.CobrancaAsaasId != pagamentoAsaasId ||
            evento.Tipo != tipo || evento.AmbienteAsaas != AsaasEnvironmentPolicy.Sandbox)
            throw new InvalidOperationException("Evento Asaas nao conciliado com a parcela.");
        var vinculoId = await db.AsaasParcelas.AsNoTracking()
            .Where(x => x.PagamentoAsaasId == pagamentoAsaasId)
            .Select(x => (Guid?)x.AsaasCobrancaVinculoId).SingleOrDefaultAsync(ct);
        if (!vinculoId.HasValue) return false;
        await using var tx = await BloquearAsync(vinculoId.Value, ct);
        var parcela = await db.AsaasParcelas.SingleAsync(
            x => x.PagamentoAsaasId == pagamentoAsaasId, ct);
        parcela.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        var estadoAnterior = parcela.Estado;
        if (tipo is "PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED")
            parcela.Confirmar(eventoId);
        else if (tipo == "PAYMENT_REFUNDED")
            parcela.Estornar(eventoId);
        else if (tipo is "PAYMENT_CHARGEBACK_REQUESTED" or "PAYMENT_CHARGEBACK_DISPUTE" or
                 "PAYMENT_CHARGEBACK")
            parcela.RegistrarChargeback(eventoId);
        else return false; // eventos nao reconhecidos nao alteram os saldos
        bool alterou = parcela.Estado != estadoAnterior;
        if (alterou) await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return alterou;
    }

    public async Task<AsaasParcelasResumo> ResumirAsync(Guid vinculoId, CancellationToken ct)
    {
        var cobranca = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == vinculoId, ct)
            ?? throw new InvalidOperationException("Reserva nao localizada.");
        cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        var parcelas = await db.AsaasParcelas.AsNoTracking()
            .Where(x => x.AsaasCobrancaVinculoId == vinculoId).ToListAsync(ct);
        var recebidas = parcelas.Where(x => x.Estado == "Recebida").ToArray();
        var integral = cobranca.QuantidadeParcelas > 1 &&
            parcelas.Count == cobranca.QuantidadeParcelas &&
            parcelas.Sum(x => x.Valor) == cobranca.Valor &&
            recebidas.Length == parcelas.Count;
        return new AsaasParcelasResumo(parcelas.Count, recebidas.Length,
            recebidas.Sum(x => x.Valor),
            parcelas.Count(x => x.Estado == "Estornada"),
            parcelas.Count(x => x.Estado == "Chargeback"), integral);
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BloquearAsync(
        Guid vinculoId, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var recurso = "Asaas:Parcelas:" + vinculoId.ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DECLARE @resultado int; EXEC @resultado = sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50031, 'Bloqueio de parcelas indisponivel.', 1;", ct);
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }
}

public sealed record AsaasParcelaVerificada(string PagamentoAsaasId, int Numero, decimal Valor);
public sealed record AsaasParcelasResumo(
    int TotalParcelas, int ParcelasRecebidas, decimal ValorRecebido,
    int ParcelasEstornadas, int ParcelasEmChargeback, bool TodasRecebidas);
