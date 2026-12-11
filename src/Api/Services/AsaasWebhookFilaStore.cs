using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Gerencia exclusivamente o ciclo de leases da fila Sandbox. Nao processa
/// payloads, eventos financeiros, pagamentos ou chamadas remotas ao Asaas.
/// </summary>
public sealed class AsaasWebhookFilaStore(
    Context db, IConfiguration config, AsaasWebhookRecepcaoGenerica inbox)
{
    private const int MaxTentativas = 3;
    public bool Habilitado => inbox.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:QueueReservationEnabled");

    private bool RecuperacaoHabilitada => Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:QueueRecoveryEnabled");

    public async Task<AsaasEventoFilaReserva?> ReservarProximoAsync(CancellationToken ct)
    {
        ExigirHabilitado();
        const string sql = """
            ;WITH proximo AS
            (
                SELECT TOP (1) EventoId, Estado, Tentativas, LeaseId,
                    LeaseAteUtc, AtualizadoEmUtc
                FROM dbo.AsaasEventoFila WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE AmbienteAsaas = 'Sandbox' AND Estado = 'Pendente'
                  AND Tentativas < 3
                ORDER BY EnfileiradoEmUtc, EventoId
            )
            UPDATE proximo SET
                Estado = 'Reservado',
                Tentativas = Tentativas + 1,
                LeaseId = @lease,
                LeaseAteUtc = DATEADD(SECOND, 60, SYSUTCDATETIME()),
                AtualizadoEmUtc = SYSUTCDATETIME()
            OUTPUT inserted.EventoId, inserted.LeaseId, inserted.LeaseAteUtc,
                inserted.Tentativas;
            """;

        return await ExecutarAsync(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 10;
            Add(command, "@lease", DbType.Guid, Guid.NewGuid());
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
            if (!await reader.ReadAsync(ct)) return null;
            return new AsaasEventoFilaReserva(
                reader.GetString(0), reader.GetGuid(1), reader.GetDateTime(2), reader.GetInt32(3));
        }, ct);
    }

    /// <summary>Conclui apenas o lease vigente, sem marcar evento financeiro processado.</summary>
    public async Task<bool> ConcluirReservaAsync(string eventoId, Guid leaseId, CancellationToken ct)
    {
        ExigirRecuperacao();
        ValidarLease(eventoId, leaseId);
        const string sql = """
            UPDATE dbo.AsaasEventoFila SET Estado = 'Concluido',
                LeaseId = NULL, LeaseAteUtc = NULL, AtualizadoEmUtc = SYSUTCDATETIME()
            WHERE EventoId = @evento AND AmbienteAsaas = 'Sandbox'
              AND Estado = 'Reservado' AND LeaseId = @lease
              AND LeaseAteUtc > SYSUTCDATETIME();
            """;
        return await AtualizarPorLeaseAsync(sql, eventoId, leaseId, ct);
    }

    /// <summary>
    /// Falha explicita exige o token vigente. Nao aceita prazo expirado:
    /// esse caso e tratado apenas pela recuperacao sob opt-in.
    /// </summary>
    public async Task<bool> RegistrarFalhaAsync(string eventoId, Guid leaseId, CancellationToken ct)
    {
        ExigirRecuperacao();
        ValidarLease(eventoId, leaseId);
        const string sql = """
            UPDATE dbo.AsaasEventoFila SET
                Estado = CASE WHEN Tentativas >= 3 THEN 'FalhaDefinitiva' ELSE 'Pendente' END,
                LeaseId = NULL, LeaseAteUtc = NULL, AtualizadoEmUtc = SYSUTCDATETIME()
            WHERE EventoId = @evento AND AmbienteAsaas = 'Sandbox'
              AND Estado = 'Reservado' AND LeaseId = @lease
              AND LeaseAteUtc > SYSUTCDATETIME();
            """;
        return await AtualizarPorLeaseAsync(sql, eventoId, leaseId, ct);
    }

    /// <summary>
    /// Recupera no maximo um lease vencido por chamada, de forma atomica.
    /// Nao executa reprocessamento automatico nem confirma efeitos externos.
    /// </summary>
    public async Task<AsaasEventoFilaRecuperacao?> RecuperarExpiradoAsync(CancellationToken ct)
    {
        ExigirRecuperacao();
        const string sql = """
            ;WITH vencido AS
            (
                SELECT TOP (1) EventoId, AmbienteAsaas, Estado, Tentativas,
                    LeaseId, LeaseAteUtc, AtualizadoEmUtc
                FROM dbo.AsaasEventoFila WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE AmbienteAsaas = 'Sandbox' AND Estado = 'Reservado'
                  AND LeaseAteUtc <= SYSUTCDATETIME()
                ORDER BY LeaseAteUtc, EventoId
            )
            UPDATE vencido SET
                Estado = CASE WHEN Tentativas >= 3 THEN 'FalhaDefinitiva' ELSE 'Pendente' END,
                LeaseId = NULL, LeaseAteUtc = NULL, AtualizadoEmUtc = SYSUTCDATETIME()
            OUTPUT inserted.EventoId, inserted.Estado, inserted.Tentativas;
            """;
        return await ExecutarAsync(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 10;
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
            if (!await reader.ReadAsync(ct)) return null;
            return new AsaasEventoFilaRecuperacao(
                reader.GetString(0), reader.GetString(1), reader.GetInt32(2));
        }, ct);
    }

    private async Task<bool> AtualizarPorLeaseAsync(
        string sql, string eventoId, Guid leaseId, CancellationToken ct) =>
        await ExecutarAsync(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 10;
            Add(command, "@evento", DbType.String, eventoId, 150);
            Add(command, "@lease", DbType.Guid, leaseId);
            return await command.ExecuteNonQueryAsync(ct) == 1;
        }, ct);

    private async Task<T> ExecutarAsync<T>(
        Func<System.Data.Common.DbConnection, Task<T>> action, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await connection.OpenAsync(ct);
        try { return await action(connection); }
        finally { if (openedHere) await connection.CloseAsync(); }
    }

    private static void Add(System.Data.Common.DbCommand command,
        string name, DbType type, object value, int? size = null)
    {
        var p = command.CreateParameter();
        p.ParameterName = name;
        p.DbType = type;
        p.Value = value;
        if (size.HasValue) p.Size = size.Value;
        command.Parameters.Add(p);
    }

    private void ExigirHabilitado()
    {
        if (!Habilitado)
            throw new InvalidOperationException("Fila de webhook desabilitada.");
    }

    private void ExigirRecuperacao()
    {
        if (!RecuperacaoHabilitada)
            throw new InvalidOperationException("Recuperacao de fila desabilitada.");
    }

    private static void ValidarLease(string eventoId, Guid leaseId)
    {
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150 ||
            leaseId == Guid.Empty) throw new ArgumentException("Lease invalido.");
    }
}

public sealed record AsaasEventoFilaReserva(
    string EventoId, Guid LeaseId, DateTime LeaseAteUtc, int Tentativas);
public sealed record AsaasEventoFilaRecuperacao(
    string EventoId, string Estado, int Tentativas);
