using System.Data;
using Infra.Data.Base;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Services;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Ensaio da reserva Production, adesao e mensalidade avulsas em LocalDB descartavel.
/// Nao registrado no DI, sem HTTP, chaves, baixa ou permissao de envio.
/// A transicao testa o estado incerto duravel; nao autoriza cobranca real.
/// </summary>
public sealed class AsaasProductionReservaEnsaioStore(Context db, Guid databaseIdentity, Guid accountIdentity)
{
    private async Task CommitAsync(IDbContextTransaction tx,CancellationToken ct)
    {
        if(runtime is not null) await runtime.RevalidarAutoridadeAsync(db,config!,ct);
        await tx.CommitAsync(ct);
    }
    private readonly AsaasProductionRuntimeScope? runtime;
    private readonly IConfiguration? config;
    private AsaasProductionReservaEnsaioStore(Context db,AsaasProductionRuntimeScope scope,IConfiguration config)
        : this(db,scope.Db,scope.Conta) { runtime=scope; this.config=config; }
    internal static AsaasProductionReservaEnsaioStore CriarRuntime(Context db,AsaasProductionRuntimeScope scope,IConfiguration config)
    {
        if(scope.Capacidade!="Emission") throw new InvalidOperationException("Capacidade de emissao Production obrigatoria.");
        _=scope.Revalidar(config);
        return new(db,scope,config);
    }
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

    internal async Task<IDbContextTransaction> AbrirAsync(CancellationToken ct)
    {
        if(runtime is not null) return await runtime.AbrirAsync(db,config!,ct);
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

    // Toda a validação usa a mesma transação serializável e a mesma conexão marcada.
    // O titular esperado nunca substitui a origem persistida; é apenas uma exigência
    // de igualdade no ingresso da reserva da mensalidade.
    internal async Task<(AsaasClienteVinculo Cliente, Guid? Titular)> ValidarOrigemAsync(
        AsaasCobrancaVinculo registro, Guid? titularEsperado, CancellationToken ct, bool conciliacao = false)
    {
        if (registro.QuantidadeParcelas != 1 || registro.ParcelamentoAsaasId is not null)
            throw new InvalidOperationException("Ensaio restrito a cobranca avulsa.");

        if (registro.MensalidadeId is Guid mensalidadeId && mensalidadeId != Guid.Empty &&
            registro.IntencaoVendaId is null)
        {
            var mensalidade = await db.Mensalidades.AsNoTracking().Include(x => x.Contrato)
                .SingleOrDefaultAsync(x => x.Id == mensalidadeId, ct);
            if (mensalidade is null || mensalidade.DataCancelamento is not null ||
                mensalidade.Contrato.DataCancelamento is not null ||
                mensalidade.DataVencimento.Date != registro.Vencimento)
                throw new InvalidOperationException("Mensalidade inexistente, cancelada ou com vencimento divergente.");

            var titular = mensalidade.Contrato.BeneficiarioId;
            if (titular == Guid.Empty || (titularEsperado.HasValue && titularEsperado.Value != titular))
                throw new InvalidOperationException("Titular nao corresponde ao contrato persistido.");

            var pagamentos = await db.Pagamentos.AsNoTracking()
                .Where(x => x.MensalidadeId == mensalidadeId).ToListAsync(ct);
            var baixas = await db.AsaasBaixas.AsNoTracking()
                .Where(x => x.MensalidadeId == mensalidadeId).ToListAsync(ct);
            foreach (var baixa in baixas)
                baixa.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
            var financeiro = RegraFinanceira.Avaliar(mensalidade, pagamentos,
                DateTime.UtcNow.AddHours(-4).Date, baixas);
            if (financeiro.Situacao is not (StatusPagamento.Pendente or StatusPagamento.Vencido) ||
                financeiro.Saldo <= 0 || financeiro.Saldo != registro.Valor)
                throw new InvalidOperationException("Cobranca Production nao corresponde ao saldo da mensalidade.");

            var clienteMensalidade = await db.AsaasClientes.AsNoTracking()
                .SingleOrDefaultAsync(x => x.BeneficiarioId == titular, ct)
                ?? throw new InvalidOperationException("Cliente Production nao vinculado ao titular.");
            if (conciliacao)
                AsaasCobrancaAvulsaPayloadPolicy.ExigirOrigemProduction(registro, clienteMensalidade, titular);
            else
                _ = AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(registro, clienteMensalidade, titular);
            return (clienteMensalidade, titular);
        }

        if (registro.IntencaoVendaId is not Guid id || id == Guid.Empty ||
            registro.MensalidadeId is not null || titularEsperado is not null)
            throw new InvalidOperationException("Origem do ensaio invalida.");
        var adesao = await db.IntencoesVenda.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (adesao is null || adesao.Status != StatusIntencaoVenda.AguardandoPagamento ||
            adesao.ValorTotal != registro.Valor)
            throw new InvalidOperationException("Adesao nao corresponde ao saldo e estado da reserva.");
        var cliente = await db.AsaasClientes.AsNoTracking()
            .SingleOrDefaultAsync(x => x.IntencaoVendaId == id, ct)
            ?? throw new InvalidOperationException("Cliente Production nao vinculado no banco.");
        if (conciliacao)
            AsaasCobrancaAvulsaPayloadPolicy.ExigirOrigemProduction(registro, cliente, null);
        else
            _ = AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(registro, cliente);
        return (cliente, null);
    }

    public Task<Guid> ReservarAdesaoAsync(Guid solicitacao, Guid adesao, decimal valor,
        DateTime vencimento, string meio, CancellationToken ct)
        => ReservarAsync(AsaasCobrancaVinculo.CriarParaAmbiente(AsaasEnvironmentPolicy.Production,
            solicitacao, null, adesao, valor, vencimento, meio), null, ct);

    public Task<Guid> ReservarMensalidadeAsync(Guid solicitacao, Guid mensalidade, Guid titularEsperado,
        decimal valor, DateTime vencimento, string meio, CancellationToken ct)
    {
        if (titularEsperado == Guid.Empty)
            throw new InvalidOperationException("Titular esperado obrigatorio.");
        var proposta = AsaasCobrancaVinculo.CriarParaAmbiente(AsaasEnvironmentPolicy.Production,
            solicitacao, mensalidade, null, valor, vencimento, meio);
        return ReservarAsync(proposta, titularEsperado, ct);
    }

    private async Task<Guid> ReservarAsync(AsaasCobrancaVinculo proposta, Guid? titularEsperado,
        CancellationToken ct)
    {
        await using var tx = await AbrirAsync(ct);
        if(runtime is not null && runtime.Autoridade is { } autoridade && (autoridade.Adesao!=proposta.IntencaoVendaId || autoridade.Mensalidade!=proposta.MensalidadeId || autoridade.Titular!=titularEsperado))
            throw new InvalidOperationException("Reserva fora da autoridade do checkout.");
        await ValidarOrigemAsync(proposta, titularEsperado, ct);
        var mensalidade = proposta.MensalidadeId;
        var adesao = proposta.IntencaoVendaId;
        var solicitacao = proposta.SolicitacaoId;
        var existente = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.SolicitacaoId == solicitacao ||
                (mensalidade.HasValue && x.MensalidadeId == mensalidade) ||
                (adesao.HasValue && x.IntencaoVendaId == adesao), ct);
        if (existente is not null)
        {
            existente.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
            if (existente.SolicitacaoId != solicitacao || existente.IntencaoVendaId != adesao ||
                existente.MensalidadeId != mensalidade || existente.QuantidadeParcelas != 1 ||
                existente.ParcelamentoAsaasId is not null ||
                existente.Valor != proposta.Valor || existente.Vencimento != proposta.Vencimento ||
                existente.Meio != proposta.Meio)
                throw new InvalidOperationException("Reserva existente diverge da proposta.");
            await CommitAsync(tx,ct);
            return existente.Id;
        }
        db.AsaasCobrancas.Add(proposta);
        await db.SaveChangesAsync(ct);
        await CommitAsync(tx,ct);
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
            await CommitAsync(tx,ct);
            return false;
        }
        if (registro.Estado != "Pendente")
            throw new InvalidOperationException("Estado Production nao admite nova preparacao.");
        await ValidarOrigemAsync(registro, null, ct);
        registro.MarcarResultadoIncerto();
        await db.SaveChangesAsync(ct);
        await CommitAsync(tx,ct);
        return true;
    }

    /// <summary>Cria ticket avulso exclusivamente de ensaio, uma vez por reserva duravel.
    /// Nunca chama transporte dentro da transacao ou concede permissao de envio real.</summary>
    public async Task<AsaasProductionEmissaoEnsaioTicket?> PrepararEmissaoSimuladaAsync(
        Guid solicitacao, CancellationToken ct)
    {
        if (solicitacao == Guid.Empty) throw new ArgumentException("Solicitacao invalida.");
        await using var tx = await AbrirAsync(ct);
        var registro = await db.AsaasCobrancas.SingleOrDefaultAsync(x => x.SolicitacaoId == solicitacao, ct)
            ?? throw new InvalidOperationException("Reserva Production nao encontrada.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if (registro.Estado == "ReconciliacaoPendente" && registro.CobrancaAsaasId is null)
        {
            await CommitAsync(tx,ct);
            return null;
        }
        if(runtime is not null && registro.Estado=="Criada" && registro.CobrancaAsaasId is not null)
        { await CommitAsync(tx,ct); return null; }
        if (registro.Estado != "Pendente")
            throw new InvalidOperationException("Reserva Production nao permite novo ticket.");
        var (cliente, titular) = await ValidarOrigemAsync(registro, null, ct);
        runtime?.ExigirOrigem(registro.IntencaoVendaId,registro.MensalidadeId,titular);
        var payload = AsaasCobrancaAvulsaPayloadPolicy.PrepararProduction(registro, cliente, titular);
        registro.MarcarResultadoIncerto();
        await db.SaveChangesAsync(ct);
        var expectativa = new AsaasProductionReferenceExpectation(databaseIdentity, accountIdentity,
            registro.Id, registro.SolicitacaoId, registro.MensalidadeId, registro.IntencaoVendaId,
            cliente.Id, titular, payload.Customer, registro.ReferenciaExterna, registro.Valor,
            registro.Vencimento, registro.Meio, registro.AtualizadoEmUtc);
        await CommitAsync(tx,ct);
        return new(expectativa, payload,runtime is {Validacao:false});
    }
    /// <summary>
    /// Ensaio de vinculo idempotente: consome somente recibo emitido pelo cliente de leitura,
    /// nao confere baixa, permissao de envio ou aprovacao financeira. O HTTP deve ter terminado
    /// antes desta transacao; a expectativa local e revalidada sob a trava e o marcador SQL.
    /// </summary>
    public Task<AsaasProductionReferenceOutcome> ConciliarResultadoAsync(Guid solicitacao,
        AsaasProductionReferenceObservation observacao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(observacao);
        if(observacao.Operacional!=(runtime is {Validacao:false})) throw new InvalidOperationException("Recibo de capacidade divergente.");
        return VincularResultadoAsync(solicitacao, observacao.Expectativa, observacao.Resultado,
            observacao.PagamentoId, observacao.Status, ct);
    }

    internal async Task<AsaasProductionCheckoutResult> ResultadoRuntimeAsync(Guid solicitacao,CancellationToken ct)
    {
        if(runtime is null) throw new InvalidOperationException("Runtime nao configurado.");
        await using var tx=await AbrirAsync(ct);
        var row=await db.AsaasCobrancas.AsNoTracking().SingleOrDefaultAsync(x=>x.SolicitacaoId==solicitacao,ct)
            ?? throw new InvalidOperationException("Reserva Production inexistente.");
        row.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        var (_,titular)=await ValidarOrigemAsync(row,null,ct,conciliacao:true);
        runtime.ExigirOrigem(row.IntencaoVendaId,row.MensalidadeId,titular);
        if(row.Estado is not ("Criada" or "ReconciliacaoPendente") || (row.Estado=="Criada")!=(row.CobrancaAsaasId is not null))
            throw new InvalidOperationException("Resultado Production divergente.");
        _=runtime.Revalidar(config!); await CommitAsync(tx,ct);
        return new(row.Estado,row.CobrancaAsaasId,null);
    }

    /// <summary>Vinculo exclusivamente simulado, com recibo distinto do GET consultivo.</summary>
    public Task<AsaasProductionReferenceOutcome> VincularEmissaoSimuladaAsync(Guid solicitacao,
        AsaasProductionEmissaoObservation observacao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(observacao);
        if (observacao.Operacional!=(runtime is {Validacao:false}) || observacao.Status != "PENDING")
            throw new InvalidOperationException("Status de emissao sintetica invalido.");
        return VincularResultadoAsync(solicitacao, observacao.Expectativa,
            AsaasProductionReferenceOutcome.CorrespondenciaUnica, observacao.PagamentoId, observacao.Status, ct);
    }

    private async Task<AsaasProductionReferenceOutcome> VincularResultadoAsync(Guid solicitacao,
        AsaasProductionReferenceExpectation esperado, AsaasProductionReferenceOutcome resultado,
        string? pagamentoId, string? status, CancellationToken ct)
    {
        if (solicitacao == Guid.Empty || esperado.SolicitacaoId != solicitacao ||
            esperado.DatabaseIdentity != databaseIdentity || esperado.AccountIdentity != accountIdentity)
            throw new InvalidOperationException("Recibo nao corresponde ao ensaio Production.");

        await using var tx = await AbrirAsync(ct);
        var registro = await db.AsaasCobrancas.SingleOrDefaultAsync(x => x.SolicitacaoId == solicitacao, ct)
            ?? throw new InvalidOperationException("Reserva Production nao encontrada.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if (registro.Id != esperado.ReservaId || registro.MensalidadeId != esperado.MensalidadeId ||
            registro.IntencaoVendaId != esperado.IntencaoVendaId || registro.Valor != esperado.Valor ||
            registro.Meio != esperado.Meio || registro.Vencimento != esperado.Vencimento ||
            registro.ReferenciaExterna != esperado.Referencia ||
            registro.ReferenciaExterna != "pvh-" + solicitacao.ToString("N"))
            throw new InvalidOperationException("Reserva Production diverge do recibo consultivo.");

        var (cliente, titular) = await ValidarOrigemAsync(registro, esperado.Titular, ct, conciliacao: true);
        runtime?.ExigirOrigem(registro.IntencaoVendaId,registro.MensalidadeId,titular);
        if (cliente.Id != esperado.ClienteVinculoId || cliente.ClienteAsaasId != esperado.ClienteAsaasId ||
            titular != esperado.Titular)
            throw new InvalidOperationException("Responsavel persistido diverge do recibo consultivo.");

        var incerto = registro.Estado == "ReconciliacaoPendente" && registro.CobrancaAsaasId is null &&
            registro.AtualizadoEmUtc == esperado.AtualizadoEmUtc;
        if (resultado == AsaasProductionReferenceOutcome.AusenciaInconclusiva)
        {
            if (!incerto || pagamentoId is not null || status is not null)
                throw new InvalidOperationException("Ausencia nao modifica reserva vinculada ou divergente.");
            await CommitAsync(tx,ct);
            return resultado;
        }
        if (resultado != AsaasProductionReferenceOutcome.CorrespondenciaUnica ||
            pagamentoId is null || status is null ||
            await db.AsaasCobrancas.AnyAsync(x => x.Id != registro.Id && x.CobrancaAsaasId == pagamentoId, ct))
            throw new InvalidOperationException("Identificador externo ausente ou ja vinculado.");

        // Mesmo resultado pode ser reobservado; nunca substitui identificador ou refaz UPDATE.
        if (registro.Estado == "Criada" && registro.CobrancaAsaasId == pagamentoId)
        {
            await CommitAsync(tx,ct);
            return resultado;
        }
        if (!incerto)
            throw new InvalidOperationException("Reserva Production nao admite este vinculo.");
        registro.VincularCobranca(pagamentoId);
        await db.SaveChangesAsync(ct);
        await CommitAsync(tx,ct);
        return resultado;
    }
}
