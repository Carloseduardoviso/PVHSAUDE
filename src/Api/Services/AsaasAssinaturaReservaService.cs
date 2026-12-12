using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Reserva SQL da assinatura Sandbox. Nao chama Asaas; a criacao remota
/// so pode ocorrer em outra fase, apos conciliar tentativa anterior.
/// </summary>
public sealed class AsaasAssinaturaReservaService(
    Context db, AsaasAssinaturaRecorrenciaPreviaService previa,
    IConfiguration config)
{
    public bool Habilitado => previa.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:RecurringReservationEnabled");

    public async Task<AsaasAssinaturaControle> PrepararAsync(
        Guid contratoId, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Reserva de assinatura Sandbox desabilitada.");
        if (contratoId == Guid.Empty)
            throw new ArgumentException("Contrato invalido.", nameof(contratoId));

        await using var tx = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, ct);
        var recurso = "Asaas:Assinatura:" + contratoId.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50019, 'Bloqueio de assinatura indisponivel.', 1;",
            ct);

        var existente = await db.AsaasAssinaturas.SingleOrDefaultAsync(
            x => x.ContratoId == contratoId, ct);
        if (existente is not null)
        {
            if (existente.AmbienteAsaas != "Sandbox")
                throw new InvalidOperationException("Assinatura pertence a outro ambiente.");
            await tx.CommitAsync(ct);
            return existente;
        }

        var resultado = await previa.ConsultarAsync(contratoId, ct)
            ?? throw new InvalidOperationException("Contrato nao localizado.");
        if (!resultado.CalendarioConferido)
            throw new InvalidOperationException("Contrato nao elegivel a reserva de assinatura.");

        var clienteId = await (
            from c in db.Contratos.AsNoTracking()
            join cliente in db.AsaasClientes.AsNoTracking()
                on c.BeneficiarioId equals cliente.BeneficiarioId
            where c.Id == contratoId && cliente.AmbienteAsaas == "Sandbox"
            select cliente.ClienteAsaasId).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(clienteId))
            throw new InvalidOperationException("Cliente Asaas nao confirmado.");

        var registro = new AsaasAssinaturaControle(
            resultado.ContratoId, clienteId, resultado.CicloAsaas,
            resultado.Valor, resultado.PrimeiroVencimento);
        db.AsaasAssinaturas.Add(registro);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return registro;
    }

    // Cancelamento apenas do rascunho nunca enviado ao Asaas.
    // Um registro com tentativa remota exige conciliacao supervisionada.
    public async Task<bool> CancelarPreparadaAsync(
        Guid contratoId, Guid responsavelId, string motivo, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Cancelamento local desabilitado.");
        if (contratoId == Guid.Empty)
            throw new ArgumentException("Contrato invalido.");

        await using var tx = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, ct);
        var recurso = "Asaas:Assinatura:" + contratoId.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50019, 'Bloqueio de assinatura indisponivel.', 1;",
            ct);
        var registro = await db.AsaasAssinaturas.SingleOrDefaultAsync(
            x => x.ContratoId == contratoId, ct);
        if (registro is null) return false;
        registro.RegistrarCancelamentoLocal(responsavelId, motivo);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
