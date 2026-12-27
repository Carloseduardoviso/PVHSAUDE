using System.Data;
using System.Data.Common;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Binding fechado para o mesmo nucleo de ensaio. Nomes SQL abaixo sao constantes
/// internas; nenhum identificador ou SQL e recebido de configuracao, HTTP ou dados.
/// O schema persistente somente e exercitado no LocalDB descartavel GUID.
/// </summary>
internal sealed class AsaasProductionEnsaioBinding(Context db, Guid databaseIdentity, Guid accountIdentity, bool schema, AsaasProductionRuntimeScope? runtime=null,IConfiguration? config=null)
{
    public async Task<IDbContextTransaction> AbrirAsync(CancellationToken ct)
    {
        var tx = runtime is null ? await new AsaasProductionReservaEnsaioStore(db, databaseIdentity, accountIdentity).AbrirAsync(ct) :
            await runtime.AbrirAsync(db,config!,ct);
        try
        {
            if (schema)
            {
                // Banco dedicado a exatamente uma identidade. Bloqueia todo o fluxo
                // se qualquer registro divergir, inclusive aliases e registros orfaos.
                // A trava global e os locks serializaveis permanecem ate commit/rollback.
                await using var command = Comando(tx, """
                    SELECT CASE WHEN
                      EXISTS (SELECT 1 FROM dbo.AsaasProductionEvento WITH (UPDLOCK,HOLDLOCK)
                        WHERE AmbienteAsaas<>@scopeAmbiente OR DATALENGTH(AmbienteAsaas)<>20 OR DatabaseIdentity<>@scopeDb OR ContaAsaasIdentidade<>@scopeConta)
                      OR EXISTS (SELECT 1 FROM dbo.AsaasProductionFila WITH (UPDLOCK,HOLDLOCK)
                        WHERE AmbienteAsaas<>@scopeAmbiente OR DATALENGTH(AmbienteAsaas)<>20 OR DatabaseIdentity<>@scopeDb OR ContaAsaasIdentidade<>@scopeConta)
                      OR EXISTS (SELECT 1 FROM dbo.AsaasProductionDecisao WITH (UPDLOCK,HOLDLOCK)
                        WHERE AmbienteAsaas<>@scopeAmbiente OR DATALENGTH(AmbienteAsaas)<>20 OR DatabaseIdentity<>@scopeDb OR ContaAsaasIdentidade<>@scopeConta)
                      OR EXISTS (SELECT 1 FROM dbo.AsaasProductionLedger WITH (UPDLOCK,HOLDLOCK)
                        WHERE AmbienteAsaas<>@scopeAmbiente OR DATALENGTH(AmbienteAsaas)<>20 OR DatabaseIdentity<>@scopeDb OR ContaAsaasIdentidade<>@scopeConta)
                      THEN 1 ELSE 0 END;
                    """);
                Identidade(command);
                if (await command.ExecuteScalarAsync(ct) is not int drift || drift != 0)
                    throw new InvalidOperationException("Identidade persistente Production divergente.");
            }
            return tx;
        }
        catch
        {
            await tx.DisposeAsync();
            throw;
        }
    }

    internal DbCommand Comando(IDbContextTransaction tx, string sql)
    {
        if (db.Database.CurrentTransaction?.TransactionId != tx.TransactionId)
            throw new InvalidOperationException("Transacao de ensaio divergente.");
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = tx.GetDbTransaction();
        command.CommandTimeout = 10;
        if (schema)
        {
            sql = sql.Replace("dbo.AsaasProductionEventoEnsaio", "dbo.AsaasProductionEvento", StringComparison.Ordinal)
                .Replace("dbo.AsaasProductionFilaEnsaio", "dbo.AsaasProductionFila", StringComparison.Ordinal)
                .Replace("dbo.AsaasProductionDecisaoEnsaio", "dbo.AsaasProductionDecisao", StringComparison.Ordinal)
                .Replace("dbo.AsaasProductionLedgerEnsaio", "dbo.AsaasProductionLedger", StringComparison.Ordinal);
            if (sql.Contains("/*ScopeColumns*/", StringComparison.Ordinal))
                Identidade(command);
        }
        command.CommandText = sql
            .Replace("/*ScopeColumns*/", schema ? ",AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade" : "", StringComparison.Ordinal)
            .Replace("/*ScopeValues*/", schema ? ",@scopeAmbiente,@scopeDb,@scopeConta" : "", StringComparison.Ordinal)
            .Replace("/*ReceiptColumn*/", schema ? ",RecebidoEmUtc" : "", StringComparison.Ordinal)
            .Replace("/*ReceiptValue*/", schema ? ",SYSUTCDATETIME()" : "", StringComparison.Ordinal);
        return command;
    }

    private void Identidade(DbCommand command)
    {
        Add("@scopeAmbiente", AsaasEnvironmentPolicy.Production, DbType.String, 16);
        Add("@scopeDb", databaseIdentity, DbType.Guid);
        Add("@scopeConta", accountIdentity, DbType.Guid);
        void Add(string name, object value, DbType type, int? size = null)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.DbType = type;
            if (size.HasValue) parameter.Size = size.Value;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
    }
}