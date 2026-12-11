using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Apenas reserva lotes para futura inspecao. Nenhum worker, emissao financeira
/// ou retomada automatica de lease expirado sao implementados nesta etapa.
/// </summary>
public sealed class AsaasWebhookFilaStore(
    Context db, IConfiguration config, AsaasWebhookRecepcaoGenerica inbox)
{
    public bool Habilitado => inbox.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:QueueReservationEnabled");

    public async Task<AsaasEventoFilaReserva?> ReservarProximoAsync(CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Fila de webhook desabilitada.");

        // UPDATE atomico. Os hints do SQL Server impedem dois consumidores de
        // reservar a mesma linha mesmo com contextos/instancias independentes.
        const string sql = """
            ;WITH proximo AS
            (
                SELECT TOP (1) EventoId, Estado, Tentativas, LeaseId,
                    LeaseAteUtc, AtualizadoEmUtc
                FROM dbo.AsaasEventoFila WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE AmbienteAsaas = 'Sandbox' AND Estado = 'Pendente'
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

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await connection.OpenAsync(ct);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 10;
            var p = command.CreateParameter();
            p.ParameterName = "@lease";
            p.DbType = DbType.Guid;
            p.Value = Guid.NewGuid();
            command.Parameters.Add(p);
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
            if (!await reader.ReadAsync(ct)) return null;
            return new AsaasEventoFilaReserva(
                reader.GetString(0), reader.GetGuid(1), reader.GetDateTime(2), reader.GetInt32(3));
        }
        finally
        {
            if (openedHere) await connection.CloseAsync();
        }
    }
}

public sealed record AsaasEventoFilaReserva(
    string EventoId, Guid LeaseId, DateTime LeaseAteUtc, int Tentativas);
