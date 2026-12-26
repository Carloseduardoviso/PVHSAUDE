using System.Data;
using Infra.Data.Base;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Ensaio da reserva Production, somente adesao avulsa em LocalDB descartavel.
/// Nao registrado no DI, sem HTTP, chaves, baixa ou permissao de envio.
/// A transicao testa o estado incerto duravel; nao autoriza cobranca real.
/// </summary>
public sealed class AsaasProductionReservaEnsaioStore(Context db, Guid databaseIdentity, Guid accountIdentity)
{
    public static bool BancoDescartavel(string dataSource, string database)
    {
        const string prefix = "PVHSAUDE_AsaasProductionTeste_";
        return string.Equals(dataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase) &&
            database is not null && database.StartsWith(prefix, StringComparison.Ordinal) &&
            Guid.TryParseExact(database[prefix.Length..], "N", out var id) && id != Guid.Empty;
    }

    private void ExigirBanco()
    {
        if (!db.Database.IsSqlServer() || db.Database.CurrentTransaction is not null ||
            db.ChangeTracker.Entries().Any() || databaseIdentity == Guid.Empty ||
            accountIdentity == Guid.Empty || databaseIdentity == accountIdentity)
            throw new InvalidOperationException("Ensaio Production exige contexto novo e identidades distintas.");
        var connection = db.Database.GetDbConnection();
        var config = new SqlConnectionStringBuilder(connection.ConnectionString);
        if (!BancoDescartavel(config.DataSource, config.InitialCatalog) ||
            !config.IntegratedSecurity || config.AttachDBFilename.Length != 0 ||
            config.UserID.Length != 0 || config.Password.Length != 0 || config.FailoverPartner.Length != 0)
            throw new InvalidOperationException("Ensaio Production exige LocalDB descartavel sem credenciais.");
    }

    private async Task<IDbContextTransaction> AbrirAsync(CancellationToken ct)
    {
        ExigirBanco();
        var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            // Mesmo SQL, mesma transacao: trava de escopo conservadora, inclusive entre
            // origens diferentes que tentam reutilizar o mesmo solicitacaoId.
            await db.Database.ExecuteSqlRawAsync(
                "DECLARE @r int; EXEC @r = sp_getapplock @Resource='Asaas:Production:EnsaioReserva', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @r < 0 THROW 50011, 'Bloqueio Asaas indisponivel.', 1;", ct);
            var connection = db.Database.GetDbConnection();
            if (!BancoDescartavel(connection.DataSource, connection.Database))
                throw new InvalidOperationException("Banco de ensaio divergente apos abertura.");
            await using var command = connection.CreateCommand();
            command.Transaction = tx.GetDbTransaction();
            command.CommandTimeout = 10;
            command.CommandText = "SELECT [Id], [AmbienteAsaas], [DatabaseIdentity], [ContaAsaasIdentidade] FROM [dbo].[AsaasAmbienteBanco] WITH (UPDLOCK,HOLDLOCK)";
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct) || reader.GetInt32(0) != 1 ||
                !AsaasDatabaseGuard.Corresponde(reader.GetString(1), reader.GetGuid(2), reader.GetGuid(3),
                    AsaasEnvironmentPolicy.Production, databaseIdentity, accountIdentity) ||
                await reader.ReadAsync(ct))
                throw new InvalidOperationException("Marcador Production nao corresponde ao ensaio.");
            return tx;
        }
        catch
        {
            await tx.DisposeAsync();
            throw;
        }
    }

    private async Task<AsaasClienteVinculo> ExigirOrigemAsync(AsaasCobrancaVinculo registro,
        CancellationToken ct)
    {
        var origem = registro.IntencaoVendaId;
        if (origem is not Guid id || id == Guid.Empty || registro.MensalidadeId is not null ||
            registro.QuantidadeParcelas != 1 || registro.ParcelamentoAsaasId is not null)
            throw new InvalidOperationException("Ensaio restrito a adesao avulsa.");
        var adesao = await db.IntencoesVenda.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (adesao is null || adesao.Status != StatusIntencaoVenda.AguardandoPagamento ||
            adesao.ValorTotal != registro.Valor)
            throw new InvalidOperationException("Adesao nao corresponde ao saldo e estado da reserva.");
        var cliente = await db.AsaasClientes.AsNoTracking()
            .SingleOrDefaultAsync(x => x.IntencaoVendaId == id, ct)
            ?? throw new InvalidOperationException("Cliente Production nao vinculado no banco.");
        AsaasCobrancaAvulsaPayloadPolicy.ExigirOrigemProduction(registro, cliente, null);
        return cliente;
    }

    public async Task<Guid> ReservarAdesaoAsync(Guid solicitacao, Guid adesao, decimal valor,
        DateTime vencimento, string meio, CancellationToken ct)
    {
        var proposta = AsaasCobrancaVinculo.CriarParaAmbiente(AsaasEnvironmentPolicy.Production,
            solicitacao, null, adesao, valor, vencimento, meio);
        await using var tx = await AbrirAsync(ct);
        var cliente = await ExigirOrigemAsync(proposta, ct);
        _ = AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(proposta, cliente);
        var existente = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.SolicitacaoId == solicitacao || x.IntencaoVendaId == adesao, ct);
        if (existente is not null)
        {
            existente.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
            if (existente.SolicitacaoId != solicitacao || existente.IntencaoVendaId != adesao ||
                existente.MensalidadeId is not null || existente.QuantidadeParcelas != 1 ||
                existente.Valor != proposta.Valor || existente.Vencimento != proposta.Vencimento ||
                existente.Meio != proposta.Meio)
                throw new InvalidOperationException("Reserva existente diverge da proposta.");
            await tx.CommitAsync(ct);
            return existente.Id;
        }
        db.AsaasCobrancas.Add(proposta);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return proposta.Id;
    }

    // Booleano indica somente que a transicao do ensaio aconteceu pela primeira vez.
    // Nunca disponibiliza payload, credencial, chamada ou permissao de envio.
    public async Task<bool> PrepararReconciliacaoAsync(Guid solicitacao, CancellationToken ct)
    {
        if (solicitacao == Guid.Empty) throw new ArgumentException("Solicitacao invalida.");
        await using var tx = await AbrirAsync(ct);
        var registro = await db.AsaasCobrancas.SingleOrDefaultAsync(x => x.SolicitacaoId == solicitacao, ct)
            ?? throw new InvalidOperationException("Reserva Production nao encontrada.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if (registro.Estado == "ReconciliacaoPendente" && registro.CobrancaAsaasId is null)
        {
            await tx.CommitAsync(ct);
            return false;
        }
        if (registro.Estado != "Pendente")
            throw new InvalidOperationException("Estado Production nao admite nova preparacao.");
        var cliente = await ExigirOrigemAsync(registro, ct);
        _ = AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(registro, cliente);
        registro.MarcarResultadoIncerto();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
