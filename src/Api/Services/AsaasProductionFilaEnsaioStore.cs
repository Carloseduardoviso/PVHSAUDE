using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Lease de ensaio, nunca permissao de processamento ou efeito financeiro.</summary>
public sealed record AsaasProductionFilaEnsaioReserva(string EventoId, Guid LeaseId,
    DateTime LeaseAteUtc, int Tentativas);

/// <summary>
/// Fila exclusiva da fixture GUID Production, sem DI, rota ou worker. Somente controla
/// recibos segregados; nunca consulta Asaas, executa baixa, estorno ou qualquer entrega.
/// </summary>
public sealed class AsaasProductionFilaEnsaioStore(Context db, Guid databaseIdentity, Guid accountIdentity)
{
    private readonly bool schema;
    private AsaasProductionFilaEnsaioStore(Context db, Guid databaseIdentity, Guid accountIdentity, bool schema)
        : this(db, databaseIdentity, accountIdentity) => this.schema = schema;
    public static AsaasProductionFilaEnsaioStore CriarPersistenciaEnsaio(Context db, Guid databaseIdentity, Guid accountIdentity) =>
        new(db, databaseIdentity, accountIdentity, schema: true);
    private async Task CommitAsync(IDbContextTransaction tx,CancellationToken ct)
    {
        if(runtime is not null) _=runtime.Revalidar(config!);
        await tx.CommitAsync(ct);
    }
    private readonly AsaasProductionRuntimeScope? runtime;
    private readonly IConfiguration? config;
    private AsaasProductionFilaEnsaioStore(Context db,AsaasProductionRuntimeScope scope,IConfiguration config)
        :this(db,scope.Db,scope.Conta,schema:true) {runtime=scope; this.config=config;}
    internal static AsaasProductionFilaEnsaioStore CriarRuntime(Context db,AsaasProductionRuntimeScope scope,IConfiguration config)
    {
        if(scope.Capacidade is not ("Ingress" or "Worker")) throw new InvalidOperationException("Capacidade de fila Production invalida.");
        _=scope.Revalidar(config); return new(db,scope,config);
    }
    private AsaasProductionEnsaioBinding Binding => new(db, databaseIdentity, accountIdentity, schema,runtime,config);

    private sealed record Recibo(string Id, string Tipo, string Cobranca, string Hash);
    private sealed record Linha(Recibo Recibo, string Estado, int Tentativas, Guid? LeaseId, DateTime? LeaseAteUtc,
        bool ExigeLedger, Guid? LeaseConclusaoId, Guid? LeaseDecisaoId);

    private static bool IdValido(string id, string prefixo, int max) =>
        id is { Length: > 0 } && id.Length <= max && id.Length > prefixo.Length &&
        id.StartsWith(prefixo, StringComparison.Ordinal) &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static void ExigirEvento(string id)
    {
        if (!IdValido(id, "evt_", 150))
            throw new InvalidOperationException("Identificador de recibo invalido.");
    }

    private Task<IDbContextTransaction> AbrirAsync(CancellationToken ct) => Binding.AbrirAsync(ct);

    private DbCommand Comando(IDbContextTransaction tx, string sql) => Binding.Comando(tx, sql);

    private static void Add(DbCommand command, string nome, object value, DbType type, int? size = null)
    {
        var p = command.CreateParameter();
        p.ParameterName = nome;
        p.DbType = type;
        if (size.HasValue) p.Size = size.Value;
        p.Value = value;
        command.Parameters.Add(p);
    }

    private static void AddId(DbCommand command, string id) => Add(command, "@id", id, DbType.String, 150);

    private static Recibo LerRecibo(DbDataReader reader) =>
        new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3));

    private async Task<Recibo> LerReciboAsync(IDbContextTransaction tx, string id, CancellationToken ct)
    {
        await using var command = Comando(tx, """
            SELECT EventoId, Tipo, CobrancaId, PayloadHash
            FROM dbo.AsaasProductionEventoEnsaio WITH (UPDLOCK,HOLDLOCK)
            WHERE EventoId=@id;
            """);
        AddId(command, id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException("Recibo segregado nao encontrado.");
        var recibo = LerRecibo(reader);
        if (recibo.Id != id || !IdValido(recibo.Id, "evt_", 150) ||
            !AsaasEventoFinanceiroPolicy.EventoSuportado(recibo.Tipo) ||
            !IdValido(recibo.Cobranca, "pay_", 100) || recibo.Hash.Length != 64 ||
            !recibo.Hash.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F') ||
            await reader.ReadAsync(ct))
            throw new InvalidOperationException("Recibo segregado invalido.");
        return recibo;
    }

    private async Task<Linha?> LerFilaAsync(IDbContextTransaction tx, string id, CancellationToken ct)
    {
        await using var command = Comando(tx, """
            SELECT EventoId, Tipo, CobrancaId, PayloadHash, Estado, Tentativas, LeaseId, LeaseAteUtc,
                ExigeLedger, LeaseConclusaoId, LeaseDecisaoId
            FROM dbo.AsaasProductionFilaEnsaio WITH (UPDLOCK,HOLDLOCK)
            WHERE EventoId=@id;
            """);
        AddId(command, id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var item = new Linha(LerRecibo(reader), reader.GetString(4), reader.GetInt32(5),
            reader.IsDBNull(6) ? null : reader.GetGuid(6),
            reader.IsDBNull(7) ? null : reader.GetDateTime(7), reader.GetBoolean(8),
            reader.IsDBNull(9) ? null : reader.GetGuid(9), reader.IsDBNull(10) ? null : reader.GetGuid(10));
        if (item.Recibo.Id != id || item.Tentativas is < 0 or > 3 ||
            item.Estado is not ("Pendente" or "Reservado" or "Concluido" or "FalhaDefinitiva") ||
            (item.Estado == "Reservado" && (item.LeaseId is null || item.LeaseId == Guid.Empty ||
                item.LeaseAteUtc is null || item.Tentativas == 0)) ||
            (item.Estado != "Reservado" && (item.LeaseId is not null || item.LeaseAteUtc is not null)) ||
            (item.Estado == "Pendente" && item.Tentativas == 3) ||
            (item.Estado == "FalhaDefinitiva" && item.Tentativas != 3) ||
            (item.Estado == "Concluido" && item.Tentativas == 0) ||
            (item.ExigeLedger && item.Estado == "Concluido" && (item.LeaseConclusaoId is null ||
                item.LeaseConclusaoId == Guid.Empty || item.LeaseDecisaoId is null || item.LeaseDecisaoId == Guid.Empty)) ||
            ((!item.ExigeLedger || item.Estado != "Concluido") &&
                (item.LeaseConclusaoId is not null || item.LeaseDecisaoId is not null)) ||
            await reader.ReadAsync(ct))
            throw new InvalidOperationException("Estado de fila invalido.");
        return item;
    }

    private async Task<Linha?> LerFilaConferidaAsync(IDbContextTransaction tx, string id, CancellationToken ct)
    {
        var item = await LerFilaAsync(tx, id, ct);
        if (item is not null && item.Recibo != await LerReciboAsync(tx, id, ct))
            throw new InvalidOperationException("Recibo diverge do snapshot da fila.");
        return item;
    }

    public async Task<bool> EnfileirarAsync(string id, CancellationToken ct)
    {
        await using var tx = await AbrirAsync(ct);
        var novo = await EnfileirarNaTransacaoAsync(tx, id, exigeLedger: false, ct);
        await CommitAsync(tx,ct);
        return novo;
    }

    // Usado apenas dentro da transacao guardada do proprio Context.
    internal async Task<bool> EnfileirarNaTransacaoAsync(IDbContextTransaction tx, string id,
        bool exigeLedger, CancellationToken ct)
    {
        ExigirEvento(id);
        if (schema && !exigeLedger)
            throw new InvalidOperationException("Schema persistente exige fluxo atomico com ledger.");
        if (db.Database.CurrentTransaction?.TransactionId != tx.TransactionId)
            throw new InvalidOperationException("Transacao de ensaio divergente.");
        var recibo = await LerReciboAsync(tx, id, ct);
        var existente = await LerFilaConferidaAsync(tx, id, ct);
        if (existente is not null)
        {
            if (existente.ExigeLedger != exigeLedger)
                throw new InvalidOperationException("Modo de fila de ensaio diverge do recibo.");
            return false;
        }

        await using var command = Comando(tx, """
            INSERT INTO dbo.AsaasProductionFilaEnsaio
                (EventoId, Tipo, CobrancaId, PayloadHash, Estado, Tentativas, LeaseId,
                 LeaseAteUtc, EnfileiradoEmUtc, AtualizadoEmUtc, ExigeLedger/*ScopeColumns*/)
            VALUES (@id,@tipo,@cobranca,@hash,'Pendente',0,NULL,NULL,SYSUTCDATETIME(),SYSUTCDATETIME(),@exigeLedger/*ScopeValues*/);
            """);
        AddId(command, id);
        Add(command, "@tipo", recibo.Tipo, DbType.String, 100);
        Add(command, "@cobranca", recibo.Cobranca, DbType.String, 100);
        Add(command, "@hash", recibo.Hash, DbType.String, 64);
        Add(command, "@exigeLedger", exigeLedger, DbType.Boolean);
        if (await command.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidOperationException("Fila nao inserida.");
        return true;
    }
    public async Task<AsaasProductionFilaEnsaioReserva?> ReservarProximoAsync(CancellationToken ct)
    {
        await using var tx = await AbrirAsync(ct);
        string? id;
        await using (var select = Comando(tx, """
            SELECT TOP (1) EventoId FROM dbo.AsaasProductionFilaEnsaio WITH (UPDLOCK,HOLDLOCK)
            WHERE Estado='Pendente' ORDER BY EnfileiradoEmUtc, EventoId;
            """))
            id = (string?)await select.ExecuteScalarAsync(ct);
        if (id is null)
        {
            await CommitAsync(tx,ct);
            return null;
        }
        var item = await LerFilaConferidaAsync(tx, id, ct)
            ?? throw new InvalidOperationException("Fila desapareceu.");
        if (item.Estado != "Pendente" || item.Tentativas >= 3)
            throw new InvalidOperationException("Fila nao reservavel.");

        var lease = Guid.NewGuid();
        await using var update = Comando(tx, """
            DECLARE @reservado TABLE (LeaseAteUtc datetime2 NOT NULL);
            UPDATE dbo.AsaasProductionFilaEnsaio SET Estado='Reservado', Tentativas=Tentativas+1,
                LeaseId=@lease, LeaseAteUtc=DATEADD(SECOND,60,SYSUTCDATETIME()), AtualizadoEmUtc=SYSUTCDATETIME()
            OUTPUT inserted.LeaseAteUtc INTO @reservado
            WHERE EventoId=@id AND Estado='Pendente' AND Tentativas<3;
            SELECT LeaseAteUtc FROM @reservado;
            """);
        AddId(update, id);
        Add(update, "@lease", lease, DbType.Guid);
        if (await update.ExecuteScalarAsync(ct) is not DateTime expires)
            throw new InvalidOperationException("Reserva de fila nao persistida.");
        await CommitAsync(tx,ct);
        return new(id, lease, DateTime.SpecifyKind(expires, DateTimeKind.Utc), item.Tentativas + 1);
    }

    public Task<bool> ConcluirAsync(string id, Guid lease, CancellationToken ct) =>
        AlterarAsync(id, lease, concluir: true, recuperar: false, ct);

    public Task<bool> FalharAsync(string id, Guid lease, CancellationToken ct) =>
        AlterarAsync(id, lease, concluir: false, recuperar: false, ct);

    public Task<bool> RecuperarExpiradoAsync(string id, CancellationToken ct) =>
        AlterarAsync(id, null, concluir: false, recuperar: true, ct);

    private async Task<bool> AlterarAsync(string id, Guid? lease, bool concluir, bool recuperar,
        CancellationToken ct)
    {
        ExigirEvento(id);
        if (!recuperar && (!lease.HasValue || lease.Value == Guid.Empty))
            throw new InvalidOperationException("Lease invalido.");
        await using var tx = await AbrirAsync(ct);
        var item = await LerFilaConferidaAsync(tx, id, ct);
        if (concluir && item?.ExigeLedger == true)
            throw new InvalidOperationException("Fluxo financeiro exige conclusao atomica com ledger.");
        if (item is null || item.Estado != "Reservado" ||
            (!recuperar && item.LeaseId != lease))
        {
            await CommitAsync(tx,ct);
            return false;
        }

        // Tempo SQL, no instante da gravacao: conclusao/falha so com lease vigente;
        // recuperacao explicita so quando expirado, nunca renova ou processa automaticamente.
        const string vigente = """
            UPDATE dbo.AsaasProductionFilaEnsaio SET
                Estado=CASE WHEN @concluir=1 THEN 'Concluido' WHEN Tentativas>=3 THEN 'FalhaDefinitiva' ELSE 'Pendente' END,
                LeaseId=NULL, LeaseAteUtc=NULL, AtualizadoEmUtc=SYSUTCDATETIME()
            WHERE EventoId=@id AND Estado='Reservado' AND LeaseId=@lease AND LeaseAteUtc>SYSUTCDATETIME();
            """;
        const string expirado = """
            UPDATE dbo.AsaasProductionFilaEnsaio SET
                Estado=CASE WHEN Tentativas>=3 THEN 'FalhaDefinitiva' ELSE 'Pendente' END,
                LeaseId=NULL, LeaseAteUtc=NULL, AtualizadoEmUtc=SYSUTCDATETIME()
            WHERE EventoId=@id AND Estado='Reservado' AND LeaseId=@lease AND LeaseAteUtc<=SYSUTCDATETIME();
            """;
        await using var update = Comando(tx, recuperar ? expirado : vigente);
        AddId(update, id);
        Add(update, "@lease", item.LeaseId!.Value, DbType.Guid);
        if (!recuperar) Add(update, "@concluir", concluir, DbType.Boolean);
        var affected = await update.ExecuteNonQueryAsync(ct);
        if (affected is < 0 or > 1)
            throw new InvalidOperationException("Transicao de fila invalida.");
        await CommitAsync(tx,ct);
        return affected == 1;
    }

    internal async Task<bool> RecuperarProximoExpiradoAsync(CancellationToken ct)
    {
        if(runtime?.Capacidade!="Worker") throw new InvalidOperationException("Capacidade de recuperacao Production obrigatoria.");
        await using var tx=await AbrirAsync(ct);
        await using var cmd=Comando(tx,"""
            ;WITH c AS (SELECT TOP(1) * FROM dbo.AsaasProductionFilaEnsaio WITH(UPDLOCK,HOLDLOCK)
                WHERE Estado='Reservado' AND LeaseAteUtc<=SYSUTCDATETIME() ORDER BY LeaseAteUtc,EventoId)
            UPDATE c SET Estado=CASE WHEN Tentativas>=3 THEN 'FalhaDefinitiva' ELSE 'Pendente' END,
                LeaseId=NULL,LeaseAteUtc=NULL,AtualizadoEmUtc=SYSUTCDATETIME();
            """);
        var count=await cmd.ExecuteNonQueryAsync(ct);
        if(count is <0 or >1) throw new InvalidOperationException("Recuperacao Production invalida.");
        _=runtime.Revalidar(config!); await CommitAsync(tx,ct);
        return count==1;
    }

    private async Task<bool> LeaseVigenteAsync(IDbContextTransaction tx, string id, Guid lease,
        CancellationToken ct)
    {
        await using var command = Comando(tx, """
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM dbo.AsaasProductionFilaEnsaio WITH (UPDLOCK,HOLDLOCK)
                WHERE EventoId=@id AND Estado='Reservado' AND LeaseId=@lease AND LeaseAteUtc>SYSUTCDATETIME()
            ) THEN 1 ELSE 0 END;
            """);
        AddId(command, id);
        Add(command, "@lease", lease, DbType.Guid);
        return await command.ExecuteScalarAsync(ct) is int vigente && vigente == 1;
    }

    private async Task<AsaasProductionFilaConsultaSnapshot> LerConsultaAsync(
        IDbContextTransaction tx, string id, Guid lease, CancellationToken ct)
    {
        var item = await LerFilaConferidaAsync(tx, id, ct)
            ?? throw new InvalidOperationException("Evento de fila nao encontrado.");
        if (item.Estado != "Reservado" || item.LeaseId != lease ||
            !await LeaseVigenteAsync(tx, id, lease, ct))
            throw new InvalidOperationException("Lease de consulta nao vigente.");

        var registro = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CobrancaAsaasId == item.Recibo.Cobranca, ct)
            ?? throw new InvalidOperationException("Cobranca vinculada nao encontrada.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if (registro.Id == Guid.Empty || registro.Estado != "Criada" ||
            registro.CobrancaAsaasId != item.Recibo.Cobranca || registro.SolicitacaoId == Guid.Empty ||
            registro.ReferenciaExterna != "pvh-" + registro.SolicitacaoId.ToString("N") ||
            registro.Valor <= 0 || decimal.Round(registro.Valor, 2) != registro.Valor ||
            registro.Vencimento == default || registro.Meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new InvalidOperationException("Cobranca vinculada diverge do evento.");

        AsaasClienteVinculo cliente; Guid? titular,contrato=null;
        if(runtime is null)
            (cliente,titular)=await new AsaasProductionReservaEnsaioStore(db,databaseIdentity,accountIdentity).ValidarOrigemAsync(registro,null,ct,conciliacao:true);
        else
        {
            var origem=await new AsaasProductionEfeitoFinanceiro(db,runtime,config!).ValidarOrigemAsync(registro,ct);
            cliente=origem.Cliente; titular=origem.Titular; contrato=origem.Contrato;
        }
        if (cliente.Id == Guid.Empty || cliente.ClienteAsaasId is null ||
            !IdValido(cliente.ClienteAsaasId, "cus_", 100))
            throw new InvalidOperationException("Cliente vinculado invalido.");

        var local = new AsaasProductionReferenceExpectation(databaseIdentity, accountIdentity,
            registro.Id, registro.SolicitacaoId, registro.MensalidadeId, registro.IntencaoVendaId,
            cliente.Id, titular, cliente.ClienteAsaasId, registro.ReferenciaExterna, registro.Valor,
            registro.Vencimento, registro.Meio, registro.AtualizadoEmUtc,contrato);
        return new(item.Recibo.Id, item.Recibo.Tipo, item.Recibo.Cobranca, item.Recibo.Hash,
            lease, DateTime.SpecifyKind(item.LeaseAteUtc!.Value, DateTimeKind.Utc), item.Tentativas, item.ExigeLedger, local, schema);
    }

    /// <summary>Captura expectativa sob marcador/lease, sem manter transacao durante HTTP.</summary>
    public async Task<AsaasProductionFilaConsulta> PrepararConsultaAsync(string id, Guid lease,
        CancellationToken ct)
    {
        ExigirEvento(id);
        if (lease == Guid.Empty) throw new InvalidOperationException("Lease invalido.");
        await using var tx = await AbrirAsync(ct);
        var snapshot = await LerConsultaAsync(tx, id, lease, ct);
        await CommitAsync(tx,ct);
        return new(snapshot);
    }

    /// <summary>
    /// Registra uma observacao consultiva (somente tabela da fixture). Revalida o
    /// snapshot e o lease sob a mesma transacao; nunca marca processamento de fila,
    /// nem baixa, estorna ou altera a cobranca local.
    /// </summary>
    public Task<bool> RegistrarDecisaoAsync(AsaasProductionEventoObservation recibo,
        CancellationToken ct) => RegistrarDecisaoCoreAsync(recibo, permitirRecuperacao: false, ct);

    internal Task<bool> RegistrarDecisaoWorkerAsync(AsaasProductionEventoObservation recibo,
        CancellationToken ct) => RegistrarDecisaoCoreAsync(recibo, permitirRecuperacao: true, ct);

    private async Task<bool> RegistrarDecisaoCoreAsync(AsaasProductionEventoObservation recibo,
        bool permitirRecuperacao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recibo);
        if(recibo.Operacional!=(runtime is {Validacao:false})) throw new InvalidOperationException("Recibo de capacidade divergente.");
        if(runtime is not null && (runtime.Capacidade!="Worker" || (recibo.StatusRemoto=="REFUNDED" ? recibo.TotalEstornado!=recibo.Snapshot.Local.Valor : recibo.TotalEstornado is not null)))
            throw new InvalidOperationException("Comprovante financeiro Production divergente.");
        if (permitirRecuperacao && !schema)
            throw new InvalidOperationException("Recuperacao worker exige schema persistente de ensaio.");
        var esperado = recibo.Snapshot;
        if (esperado.SchemaPersistente != schema || esperado.Local.DatabaseIdentity != databaseIdentity || esperado.Local.AccountIdentity != accountIdentity ||
            !AsaasEventoFinanceiroPolicy.Conciliavel(esperado.Tipo, recibo.StatusRemoto))
            throw new InvalidOperationException("Recibo de decisao Production invalido.");
        await using var tx = await AbrirAsync(ct);
        var atual = await LerConsultaAsync(tx, esperado.EventoId, esperado.LeaseId, ct);
        if (atual != esperado)
            throw new InvalidOperationException("Snapshot local diverge do recibo consultivo.");

        var snapshotHash = HashSnapshot(esperado);
        var existe = await LerDecisaoConferidaAsync(tx, esperado, recibo.StatusRemoto, snapshotHash, permitirRecuperacao, ct) is not null;
        if (existe)
        {
            if (!await LeaseVigenteAsync(tx, esperado.EventoId, esperado.LeaseId, ct))
                throw new InvalidOperationException("Lease expirado durante replay.");
            await CommitAsync(tx,ct);
            return false;
        }

        await using var insert = Comando(tx, """
            INSERT INTO dbo.AsaasProductionDecisaoEnsaio
                (EventoId, LeaseId, Tipo, CobrancaId, PayloadHash, StatusRemoto, SnapshotHash, ContextHash, Tentativa, RegistradoEmUtc/*ScopeColumns*/)
            SELECT @id,@lease,@tipo,@cobranca,@hash,@status,@snapshotHash,@contextHash,@tentativa,SYSUTCDATETIME()/*ScopeValues*/
            WHERE EXISTS (SELECT 1 FROM dbo.AsaasProductionFilaEnsaio WITH (UPDLOCK,HOLDLOCK)
                WHERE EventoId=@id AND Estado='Reservado' AND LeaseId=@lease AND LeaseAteUtc>SYSUTCDATETIME());
            """);
        AddId(insert, esperado.EventoId);
        Add(insert, "@lease", esperado.LeaseId, DbType.Guid);
        Add(insert, "@tipo", esperado.Tipo, DbType.String, 100);
        Add(insert, "@cobranca", esperado.PagamentoId, DbType.String, 100);
        Add(insert, "@hash", esperado.PayloadHash, DbType.String, 64);
        Add(insert, "@status", recibo.StatusRemoto, DbType.String, 64);
        Add(insert, "@snapshotHash", snapshotHash, DbType.String, 64);
        Add(insert, "@contextHash", HashContexto(esperado), DbType.String, 64);
        Add(insert, "@tentativa", esperado.Tentativas, DbType.Int32);
        if (await insert.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidOperationException("Lease expirado ou decisao nao registrada.");
        await CommitAsync(tx,ct);
        return true;
    }

    private static string HashSnapshot(AsaasProductionFilaConsultaSnapshot snapshot) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot)));

    // O contexto nao inclui lease/expiracao/tentativa; permite nova consulta exata
    // apos recuperacao sem substituir a decisao imutavel do lease original.
    private static string HashContexto(AsaasProductionFilaConsultaSnapshot s) =>
        Convert.ToHexString(SHA256.HashData(s.SchemaPersistente
            ? JsonSerializer.SerializeToUtf8Bytes(new { s.EventoId, s.Tipo, s.PagamentoId, s.PayloadHash, s.ExigeLedger, s.Local, s.SchemaPersistente })
            : JsonSerializer.SerializeToUtf8Bytes(new { s.EventoId, s.Tipo, s.PagamentoId, s.PayloadHash, s.ExigeLedger, s.Local })));

    private sealed record DecisaoRegistrada(Guid LeaseId, string SnapshotHash, int Tentativa);


    private async Task<DecisaoRegistrada?> LerDecisaoConferidaAsync(IDbContextTransaction tx,
        AsaasProductionFilaConsultaSnapshot esperado, string status, string snapshotHash,
        bool permitirRecuperacao, CancellationToken ct)
    {
        await using var select = Comando(tx, """
            SELECT EventoId, LeaseId, Tipo, CobrancaId, PayloadHash, StatusRemoto, SnapshotHash, ContextHash, Tentativa
            FROM dbo.AsaasProductionDecisaoEnsaio WITH (UPDLOCK,HOLDLOCK)
            WHERE EventoId=@id;
            """);
        AddId(select, esperado.EventoId);
        await using var reader = await select.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var decisao = new DecisaoRegistrada(reader.GetGuid(1), reader.GetString(6), reader.GetInt32(8));
        if (reader.GetString(0) != esperado.EventoId ||
            reader.GetString(2) != esperado.Tipo || reader.GetString(3) != esperado.PagamentoId ||
            reader.GetString(4) != esperado.PayloadHash || reader.GetString(5) != status ||
            reader.GetString(7) != HashContexto(esperado) || decisao.LeaseId == Guid.Empty ||
            decisao.SnapshotHash.Length != 64 ||
            !decisao.SnapshotHash.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F') ||
            decisao.Tentativa is < 1 or > 3 ||
            (decisao.LeaseId == esperado.LeaseId &&
                (decisao.SnapshotHash != snapshotHash || decisao.Tentativa != esperado.Tentativas)) ||
            (decisao.LeaseId != esperado.LeaseId &&
                (!permitirRecuperacao || !esperado.ExigeLedger || decisao.Tentativa >= esperado.Tentativas)) ||
            await reader.ReadAsync(ct))
            throw new InvalidOperationException("Decisao existente nao corresponde ao recibo.");
        return decisao;
    }
    private static string Operacao(string tipo) =>
        tipo is "PAYMENT_CONFIRMED" or "PAYMENT_RECEIVED" ? "BAIXA" : "ESTORNO";

    private async Task<HashSet<string>> ConferirHistoricoLedgerAsync(IDbContextTransaction tx,
        AsaasProductionFilaConsultaSnapshot esperado, string origemTipo, Guid origemId, CancellationToken ct)
    {
        var local = esperado.Local;
        var resultado = new HashSet<string>(StringComparer.Ordinal);
        await using var select = Comando(tx, """
            SELECT l.EventoId,l.LeaseId,l.CobrancaId,l.ReservaId,l.SolicitacaoId,l.ClienteVinculoId,
                l.ClienteAsaasId,l.OrigemTipo,l.OrigemId,l.TitularId,l.Operacao,l.Valor,l.Meio,
                l.PayloadHash,l.SnapshotHash,
                d.EventoId,d.LeaseId,d.CobrancaId,d.Tipo,d.StatusRemoto,d.PayloadHash,d.SnapshotHash,
                l.LeaseAplicacaoId,q.ExigeLedger,q.Estado,q.LeaseConclusaoId,q.LeaseDecisaoId
            FROM dbo.AsaasProductionLedgerEnsaio l WITH (UPDLOCK,HOLDLOCK)
            LEFT JOIN dbo.AsaasProductionDecisaoEnsaio d WITH (UPDLOCK,HOLDLOCK) ON d.EventoId=l.EventoId
            LEFT JOIN dbo.AsaasProductionFilaEnsaio q WITH (UPDLOCK,HOLDLOCK) ON q.EventoId=l.EventoId
            WHERE l.CobrancaId=@cobranca;
            """);
        Add(select, "@cobranca", esperado.PagamentoId, DbType.String, 100);
        await using var reader = await select.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var operacao = reader.GetString(10);
            var titular = reader.IsDBNull(9) ? (Guid?)null : reader.GetGuid(9);
            // Reconfere origem/responsavel/valor e a decisao duravel que suportou cada lancamento.
            if (reader.GetString(2) != esperado.PagamentoId || reader.GetGuid(3) != local.ReservaId ||
                reader.GetGuid(4) != local.SolicitacaoId || reader.GetGuid(5) != local.ClienteVinculoId ||
                reader.GetString(6) != local.ClienteAsaasId || reader.GetString(7) != origemTipo ||
                reader.GetGuid(8) != origemId || titular != local.Titular ||
                reader.GetDecimal(11) != local.Valor || reader.GetString(12) != local.Meio ||
                reader.IsDBNull(15) || reader.GetString(0) != reader.GetString(15) ||
                reader.GetGuid(1) != reader.GetGuid(16) || reader.GetString(2) != reader.GetString(17) ||
                !AsaasEventoFinanceiroPolicy.PodeBaixar(reader.GetString(18), reader.GetString(19)) ||
                operacao != Operacao(reader.GetString(18)) ||
                reader.GetString(13) != reader.GetString(20) || reader.GetString(14) != reader.GetString(21) ||
                reader.GetGuid(22) == Guid.Empty || reader.IsDBNull(23) ||
                (reader.GetBoolean(23) && (reader.GetString(24) != "Concluido" || reader.IsDBNull(25) ||
                    reader.IsDBNull(26) || reader.GetGuid(25) != reader.GetGuid(22) || reader.GetGuid(26) != reader.GetGuid(1))) ||
                (!reader.GetBoolean(23) && reader.GetGuid(22) != reader.GetGuid(1)) ||
                !resultado.Add(operacao))
                throw new InvalidOperationException("Historico de ledger sintetico divergente.");
        }
        if (resultado.Contains("ESTORNO") && !resultado.Contains("BAIXA"))
            throw new InvalidOperationException("Historico sem baixa original.");
        return resultado;
    }

    /// <summary>Ledger append-only exclusivamente da fixture GUID. Exige recibo GET e
    /// decisao persistida, lease vigente, origem e valor atuais. Nao altera pagamentos,
    /// baixas legadas, adesoes, carteirinhas ou estado da fila; parcial/pendente nao estorna.
    /// </summary>
    public Task<bool> AplicarLedgerEnsaioAsync(AsaasProductionEventoObservation recibo, CancellationToken ct) =>
        AplicarFluxoCoreAsync(recibo, concluirFluxo: false, ct);

    /// <summary>Fluxo de ensaio: ledger e conclusao do lease compartilham a transacao.</summary>
    public Task<bool> AplicarEConcluirFluxoEnsaioAsync(AsaasProductionEventoObservation recibo, CancellationToken ct) =>
        AplicarFluxoCoreAsync(recibo, concluirFluxo: true, ct);

    private async Task<bool> AplicarFluxoCoreAsync(AsaasProductionEventoObservation recibo,
        bool concluirFluxo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recibo);
        if(recibo.Operacional!=(runtime is {Validacao:false})) throw new InvalidOperationException("Recibo de capacidade divergente.");
        if(runtime is not null && (runtime.Capacidade!="Worker" || (recibo.StatusRemoto=="REFUNDED" ? recibo.TotalEstornado!=recibo.Snapshot.Local.Valor : recibo.TotalEstornado is not null)))
            throw new InvalidOperationException("Comprovante financeiro Production divergente.");
        var esperado = recibo.Snapshot;
        var local = esperado.Local;
        if (esperado.SchemaPersistente != schema || local.DatabaseIdentity != databaseIdentity || local.AccountIdentity != accountIdentity ||
            !AsaasEventoFinanceiroPolicy.Conciliavel(esperado.Tipo, recibo.StatusRemoto))
            throw new InvalidOperationException("Recibo financeiro sintetico invalido.");
        await using var tx = await AbrirAsync(ct);
        if(runtime is not null)
        {
            if(!concluirFluxo) throw new InvalidOperationException("Runtime exige efeito e conclusao atomicos.");
            await new AsaasProductionEfeitoFinanceiro(db,runtime,config!).BloquearOrigemAsync(esperado,ct);
        }
        var atual = await LerConsultaAsync(tx, esperado.EventoId, esperado.LeaseId, ct);
        if (atual != esperado || atual.ExigeLedger != concluirFluxo)
            throw new InvalidOperationException("Snapshot ou modo do fluxo diverge da decisao financeira.");
        var decisao = await LerDecisaoConferidaAsync(tx, esperado, recibo.StatusRemoto,
            HashSnapshot(esperado), permitirRecuperacao: concluirFluxo, ct)
            ?? throw new InvalidOperationException("Decisao consultiva ainda nao persistida.");

        if (!AsaasEventoFinanceiroPolicy.PodeBaixar(esperado.Tipo, recibo.StatusRemoto))
        {
            await CommitAsync(tx,ct);
            return false;
        }
        var aplicou = await AplicarLedgerCoreAsync(tx, esperado, decisao, ct);
        if (concluirFluxo)
        {
            // Inclusive quando outra decisao ja produziu a mesma operacao, o historico
            // foi revalidado. Este UPDATE e o INSERT do ledger sao indivisiveis.
            await using var complete = Comando(tx, """
                UPDATE dbo.AsaasProductionFilaEnsaio SET Estado='Concluido',
                    LeaseConclusaoId=@lease, LeaseDecisaoId=@leaseDecisao,
                    LeaseId=NULL, LeaseAteUtc=NULL, AtualizadoEmUtc=SYSUTCDATETIME()
                WHERE EventoId=@id AND Estado='Reservado' AND ExigeLedger=1
                    AND LeaseId=@lease AND LeaseAteUtc>SYSUTCDATETIME();
                """);
            AddId(complete, esperado.EventoId);
            Add(complete, "@lease", esperado.LeaseId, DbType.Guid);
            Add(complete, "@leaseDecisao", decisao.LeaseId, DbType.Guid);
            if (await complete.ExecuteNonQueryAsync(ct) != 1)
                throw new InvalidOperationException("Lease expirado ou conclusao nao registrada.");
        }
        await CommitAsync(tx,ct);
        return concluirFluxo || aplicou;
    }

    private async Task<bool> AplicarLedgerCoreAsync(IDbContextTransaction tx,
        AsaasProductionFilaConsultaSnapshot esperado, DecisaoRegistrada decisao, CancellationToken ct)
    {
        var local = esperado.Local;
        var origemTipo = local.MensalidadeId.HasValue ? "Mensalidade" : "Adesao";
        var origemId = local.MensalidadeId ?? local.IntencaoVendaId
            ?? throw new InvalidOperationException("Origem de ledger sintetico invalida.");
        var operacao = Operacao(esperado.Tipo);
        var historico = await ConferirHistoricoLedgerAsync(tx, esperado, origemTipo, origemId, ct);
        if(runtime is not null) await new AsaasProductionEfeitoFinanceiro(db,runtime,config!).AplicarAsync(esperado,operacao,historico.Contains(operacao),ct);
        if (historico.Contains(operacao))
        {
            if (!await LeaseVigenteAsync(tx, esperado.EventoId, esperado.LeaseId, ct))
                throw new InvalidOperationException("Lease expirado durante replay.");
            return false;
        }
        if (operacao == "ESTORNO" && !historico.Contains("BAIXA"))
            throw new InvalidOperationException("Estorno exige baixa integral anterior.");

        await using var insert = Comando(tx, """
            INSERT INTO dbo.AsaasProductionLedgerEnsaio
                (EventoId,LeaseId,LeaseAplicacaoId,CobrancaId,ReservaId,SolicitacaoId,ClienteVinculoId,ClienteAsaasId,
                 OrigemTipo,OrigemId,TitularId,Operacao,Valor,Meio,PayloadHash,SnapshotHash,RegistradoEmUtc/*ScopeColumns*/)
            SELECT @id,@leaseDecisao,@lease,@cobranca,@reserva,@solicitacao,@clienteVinculo,@cliente,
                @origemTipo,@origemId,@titular,@operacao,@valor,@meio,@hash,@snapshotHash,SYSUTCDATETIME()/*ScopeValues*/
            WHERE EXISTS (SELECT 1 FROM dbo.AsaasProductionFilaEnsaio WITH (UPDLOCK,HOLDLOCK)
                WHERE EventoId=@id AND Estado='Reservado' AND LeaseId=@lease AND LeaseAteUtc>SYSUTCDATETIME());
            """);
        AddId(insert, esperado.EventoId);
        Add(insert, "@lease", esperado.LeaseId, DbType.Guid);
        Add(insert, "@leaseDecisao", decisao.LeaseId, DbType.Guid);
        Add(insert, "@cobranca", esperado.PagamentoId, DbType.String, 100);
        Add(insert, "@reserva", local.ReservaId, DbType.Guid);
        Add(insert, "@solicitacao", local.SolicitacaoId, DbType.Guid);
        Add(insert, "@clienteVinculo", local.ClienteVinculoId, DbType.Guid);
        Add(insert, "@cliente", local.ClienteAsaasId, DbType.String, 100);
        Add(insert, "@origemTipo", origemTipo, DbType.String, 12);
        Add(insert, "@origemId", origemId, DbType.Guid);
        Add(insert, "@titular", (object?)local.Titular ?? DBNull.Value, DbType.Guid);
        Add(insert, "@operacao", operacao, DbType.String, 10);
        Add(insert, "@valor", local.Valor, DbType.Decimal);
        insert.Parameters["@valor"].Precision = 18;
        insert.Parameters["@valor"].Scale = 2;
        Add(insert, "@meio", local.Meio, DbType.String, 20);
        Add(insert, "@hash", esperado.PayloadHash, DbType.String, 64);
        Add(insert, "@snapshotHash", decisao.SnapshotHash, DbType.String, 64);
        if (await insert.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidOperationException("Lease expirado ou ledger nao registrado.");
        return true;
    }
}