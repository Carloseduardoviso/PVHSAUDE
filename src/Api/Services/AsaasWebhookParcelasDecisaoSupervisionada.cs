using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Fecha o lease com auditoria somente se a ponte ja encaminhou um evento
/// de parcela integra a inbox financeira. Nunca confirma pagamento ou baixa adesao.
/// Chamador deve validar permissao administrativa antes de invocar.
/// </summary>
public sealed class AsaasWebhookParcelasDecisaoSupervisionada(
    Context db, IConfiguration config, AsaasWebhookParcelasPonteSupervisionada ponte)
{
    public bool Habilitado => ponte.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:InstallmentBridgeDecisionEnabled") &&
        config.GetValue<bool>("Asaas:Sandbox:SupervisedDecisionEnabled");

    public async Task<bool> EncaminharEConcluirAsync(
        AsaasEventoFilaReserva lease, string responsavelId, string justificativa,
        CancellationToken ct)
    {
        if (!Habilitado) throw new InvalidOperationException("Decisao da ponte desabilitada.");
        var registro = new AsaasWebhookDecisaoAuditoria(lease.EventoId,
            lease.LeaseId, lease.Tentativas, "EncaminharRevisao",
            responsavelId, justificativa);
        var resultado = await ponte.EncaminharAsync(lease, ct);
        if (resultado.Estado is not ("Encaminhado" or "JaEncaminhado"))
            return false;

        // Fase 9: sem fechamento do lease caso evento financeiro ou metadados
        // tenham desaparecido ou mudado desde a inspecao supervisionada.
        var connection = db.Database.GetDbConnection();
        bool openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await connection.OpenAsync(ct);
        try
        {
            await using var tx = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var command = connection.CreateCommand();
            command.Transaction = tx;
            command.CommandTimeout = 10;
            command.CommandText = """
                UPDATE f SET
                    f.Estado = 'Concluido', f.LeaseId = NULL, f.LeaseAteUtc = NULL,
                    f.AtualizadoEmUtc = SYSUTCDATETIME()
                FROM dbo.AsaasEventoFila f
                INNER JOIN dbo.AsaasEventoRecepcao r ON r.EventoId = f.EventoId
                INNER JOIN dbo.AsaasEventoWebhook e ON e.EventoId = f.EventoId
                INNER JOIN dbo.AsaasParcelaControle p ON p.PagamentoAsaasId = e.CobrancaAsaasId
                INNER JOIN dbo.AsaasCobrancaVinculo v ON v.Id = p.AsaasCobrancaVinculoId
                WHERE f.EventoId = @evento AND f.AmbienteAsaas = 'Sandbox'
                  AND f.Estado = 'Reservado' AND f.LeaseId = @lease
                  AND f.Tentativas = @tentativas
                  AND f.LeaseAteUtc > SYSUTCDATETIME()
                  AND r.AmbienteAsaas = 'Sandbox' AND r.Tipo = e.Tipo
                  AND e.AmbienteAsaas = 'Sandbox' AND e.ProcessadoEmUtc IS NULL
                  AND p.AmbienteAsaas = 'Sandbox' AND v.AmbienteAsaas = 'Sandbox'
                  AND v.ParcelamentoAsaasId = p.ParcelamentoAsaasId
                  AND v.QuantidadeParcelas > 1 AND v.Estado = 'Criada'
                  AND NOT EXISTS (
                    SELECT 1 FROM dbo.AsaasWebhookDecisaoAuditoria a
                    WHERE a.EventoId = f.EventoId
                  );
                """;
            static void P(System.Data.Common.DbCommand cmd, string name,
                DbType type, object value, int size = 0)
            {
                var param = cmd.CreateParameter();
                param.ParameterName = name; param.DbType = type;
                param.Value = value;
                if (size > 0) param.Size = size;
                cmd.Parameters.Add(param);
            }
            P(command, "@evento", DbType.String, registro.EventoId, 150);
            P(command, "@lease", DbType.Guid, registro.LeaseId);
            P(command, "@tentativas", DbType.Int32, registro.Tentativa);
            if (await command.ExecuteNonQueryAsync(ct) != 1)
            {
                await tx.RollbackAsync(ct);
                return false;
            }

            // Audita e atualiza a inbox genérica no MESMO commit. A inbox financeira
            // permanece pendente de conciliação autenticada por GET.
            await using var audit = connection.CreateCommand();
            audit.Transaction = tx;
            audit.CommandTimeout = 10;
            audit.CommandText = """
                INSERT INTO dbo.AsaasWebhookDecisaoAuditoria
                    (Id, EventoId, AmbienteAsaas, Decisao, ResponsavelId,
                     Justificativa, LeaseId, Tentativa, RegistradoEmUtc)
                VALUES (@id, @evento, 'Sandbox', 'EncaminharRevisao', @responsavel,
                        @justificativa, @lease, @tentativa, SYSUTCDATETIME());
                UPDATE dbo.AsaasEventoRecepcao
                   SET ProcessadoEmUtc = SYSUTCDATETIME()
                 WHERE EventoId = @evento AND AmbienteAsaas = 'Sandbox'
                   AND ProcessadoEmUtc IS NULL;
                IF @@ROWCOUNT <> 1
                    THROW 50038, 'Evento da inbox nao pode ser marcado duas vezes.', 1;
                """;
            P(audit, "@id", DbType.Guid, registro.Id);
            P(audit, "@evento", DbType.String, registro.EventoId, 150);
            P(audit, "@responsavel", DbType.String, registro.ResponsavelId, 120);
            P(audit, "@justificativa", DbType.String, registro.Justificativa, 500);
            P(audit, "@lease", DbType.Guid, registro.LeaseId);
            P(audit, "@tentativa", DbType.Int32, registro.Tentativa);
            await audit.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }
        finally { if (openedHere) await connection.CloseAsync(); }
    }
}
