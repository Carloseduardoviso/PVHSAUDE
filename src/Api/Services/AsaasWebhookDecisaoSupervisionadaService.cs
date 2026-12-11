using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Grava decisao humana somente no Sandbox, em transacao SQL atomica com
/// o fechamento do lease. Nunca concilia ou baixa pagamentos.
/// Chamador deve validar identidade e permissao do responsavel antes de invocar.
/// </summary>
public sealed class AsaasWebhookDecisaoSupervisionadaService(
    Context db, IConfiguration config, AsaasWebhookInspecaoSupervisionada inspecao)
{
    public bool Habilitado => inspecao.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:SupervisedDecisionEnabled");

    public async Task<bool> RegistrarAsync(AsaasEventoFilaReserva reserva,
        string decisao, string responsavelId, string justificativa, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Decisoes supervisionadas desabilitadas.");
        // Dados de auditoria validados na entidade, antes de qualquer escrita.
        var registro = new AsaasWebhookDecisaoAuditoria(reserva.EventoId,
            reserva.LeaseId, reserva.Tentativas, decisao, responsavelId, justificativa);
        var resultado = await inspecao.InspecionarAsync(reserva, ct);
        if (!resultado.IntegridadeValida || resultado.Tentativas != reserva.Tentativas)
            return false;

        // Uma unica transacao: impedir que o lease seja consumido sem auditoria,
        // ou que uma decisao persista sem que o lease tenha sido fechado.
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await connection.OpenAsync(ct);
        try
        {
            await using var transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, ct);
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 10;
            cmd.CommandText = """
                UPDATE dbo.AsaasEventoFila SET
                    Estado = 'Concluido', LeaseId = NULL, LeaseAteUtc = NULL,
                    AtualizadoEmUtc = SYSUTCDATETIME()
                WHERE EventoId = @evento AND AmbienteAsaas = 'Sandbox'
                  AND Estado = 'Reservado' AND LeaseId = @lease
                  AND Tentativas = @tentativas
                  AND LeaseAteUtc > SYSUTCDATETIME()
                  AND EXISTS (
                    SELECT 1 FROM dbo.AsaasEventoRecepcao e
                    WHERE e.EventoId = @evento AND e.AmbienteAsaas = 'Sandbox'
                  );
                """;
            static void Param(System.Data.Common.DbCommand command, string name,
                DbType type, object value, int? size = null)
            {
                var param = command.CreateParameter();
                param.ParameterName = name;
                param.DbType = type;
                param.Value = value;
                if (size is not null) param.Size = size.Value;
                command.Parameters.Add(param);
            }
            Param(cmd, "@evento", DbType.String, reserva.EventoId, 150);
            Param(cmd, "@lease", DbType.Guid, reserva.LeaseId);
            Param(cmd, "@tentativas", DbType.Int32, reserva.Tentativas);
            if (await cmd.ExecuteNonQueryAsync(ct) != 1)
            {
                await transaction.RollbackAsync(ct);
                return false;
            }

            // UNIQUE(EventoId) no SQL Server impede dupla decisao mesmo sob
            // concorrencia entre processos. A transacao reverte o fechamento.
            await using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandTimeout = 10;
            insert.CommandText = """
                INSERT INTO dbo.AsaasWebhookDecisaoAuditoria
                    (Id, EventoId, AmbienteAsaas, Decisao, ResponsavelId,
                     Justificativa, LeaseId, Tentativa, RegistradoEmUtc)
                VALUES (@id, @evento, 'Sandbox', @decisao, @responsavel,
                        @justificativa, @lease, @tentativa, SYSUTCDATETIME());
                """;
            Param(insert, "@id", DbType.Guid, registro.Id);
            Param(insert, "@evento", DbType.String, registro.EventoId, 150);
            Param(insert, "@decisao", DbType.String, registro.Decisao, 32);
            Param(insert, "@responsavel", DbType.String, registro.ResponsavelId, 120);
            Param(insert, "@justificativa", DbType.String, registro.Justificativa, 500);
            Param(insert, "@lease", DbType.Guid, registro.LeaseId);
            Param(insert, "@tentativa", DbType.Int32, registro.Tentativa);
            await insert.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        finally
        {
            if (openedHere) await connection.CloseAsync();
        }
    }

    public async Task<AsaasWebhookDecisaoAuditoria?> ConsultarAsync(
        string eventoId, CancellationToken ct)
    {
        if (!Habilitado) throw new InvalidOperationException("Auditoria desabilitada.");
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150)
            throw new ArgumentException("Evento invalido.", nameof(eventoId));
        return await db.AsaasWebhookDecisoesAuditoria.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EventoId == eventoId &&
                x.AmbienteAsaas == "Sandbox", ct);
    }
}
