using System.Data;
using System.Security.Cryptography;
using System.Text;
using Infra.Data.Base;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Shared;

namespace PVHSAUDE.Api.Services;

/// <summary>Escopo do adaptador operacional, sem segredos serializados. A validacao
/// executa o mesmo caminho exclusivamente em LocalDB descartavel e handler terminal.
/// Uma futura liberacao exige a policy global, nao apenas um flag de configuracao.</summary>
internal sealed class AsaasProductionRuntimeScope
{
    internal Guid Db { get; }
    internal Guid Conta { get; }
    internal string ContaRemota { get; }
    internal bool Validacao { get; }
    internal string Capacidade { get; }
    internal AsaasProductionCheckoutAuthority? Autoridade {get;private init;}
    private string? checkout {get;init;}
    private readonly byte[]? webhookDigest;
    private readonly string servidor;
    private readonly string banco;
    private readonly byte[] digest;
    private readonly string chave;
    internal const string TokenFicticio = "$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET";

    private AsaasProductionRuntimeScope(Guid db,Guid conta,string remote,string server,string database,bool validacao,string chave,string capacidade,string? webhook)
    {
        Db=db; Conta=conta; ContaRemota=remote; servidor=server; banco=database; Validacao=validacao; Capacidade=capacidade; webhookDigest=webhook is null?null:SHA256.HashData(Encoding.UTF8.GetBytes(webhook));
        this.chave=chave; digest=SHA256.HashData(Encoding.UTF8.GetBytes(chave));
    }

    internal static AsaasProductionRuntimeScope Exigir(IConfiguration config,bool validacao,string capacidade="Emission")
    {
        // O transporte real continua inacessivel enquanto a policy retornar false.
        if (!validacao && !AsaasProductionRuntimePolicy.Avaliar(config).PodeOperar)
            throw new InvalidOperationException("Runtime Production nao homologado.");
        if(capacidade is not ("Emission" or "Ingress" or "Worker")) throw new InvalidOperationException("Capacidade Production invalida.");
        var server=config["Asaas:Production:DatabaseServer"];
        var database=config["Asaas:Production:DatabaseName"];
        var remote=config["Asaas:Production:RemoteAccountId"];
        var rawKey=config["Asaas:Production:ApiKey"];
        var webhook=capacidade=="Ingress"?config["Asaas:Production:WebhookAuthToken"]:null;
        bool False(string flag)=>AsaasProductionRuntimePolicy.ExplicitamenteFalso(config[flag]);
        bool Off(string flag)=>config[flag] is null || False(flag);
        if (config["Asaas:Environment"]!=AsaasEnvironmentPolicy.Production || !False("Asaas:Enabled") ||
            AsaasProductionRuntimePolicy.SandboxFlags.Any(x=>!False("Asaas:"+x)) ||
            !string.IsNullOrEmpty(config["Asaas:ApiKey"]) || !string.IsNullOrEmpty(config["Asaas:Sandbox:ApiKey"]) ||
            !string.IsNullOrEmpty(config["Asaas:WebhookAuthToken"]) ||
            !Off("Asaas:Production:ReadOnlyProbeEnabled") || !Off("Asaas:Production:EmissionSimulationEnabled") ||
            !Off("Asaas:Production:HttpContractSimulationEnabled") || !Off("Asaas:Production:IngressSimulationEnabled") ||
            !Off("Asaas:Production:WorkerSimulationEnabled") ||
            !Guid.TryParse(config["Asaas:DatabaseIdentity"],out var db) || db==Guid.Empty ||
            !Guid.TryParse(config["Asaas:Production:AccountIdentity"],out var conta) || conta==Guid.Empty || conta==db ||
            remote is not {Length: >0 and <=150} || !remote.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_') ||
            server is not {Length: >0 and <=256} || server.Any(char.IsControl) || server.Trim()!=server ||
            database is not {Length: >0 and <=128} || database.Any(char.IsControl) || database.Trim()!=database ||
            new[]{"master","model","msdb","tempdb"}.Contains(database,StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Escopo Production invalido.");
        if (validacao)
        {
            if (!AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:RuntimeValidationEnabled"]) ||
                !Off("Asaas:Production:RuntimeEnabled") || !Off("Asaas:Production:OperationalEmissionEnabled") ||
                !Off("Asaas:Production:OperationalIngressEnabled") || !Off("Asaas:Production:OperationalWorkerEnabled") || !Off("Asaas:Production:OperationalFinancialPostingEnabled") || !Off("Asaas:Production:OperationalPublicCheckoutEnabled") ||
                !Off("Asaas:Production:OperationalMensalidadeCheckoutEnabled") || !Off("Asaas:Production:OperationalSecondViaEnabled") || !string.IsNullOrEmpty(config["Asaas:Production:WebhookAuthToken"]) ||
                remote!="account_synthetic" || !string.IsNullOrEmpty(rawKey) ||
                !AsaasProductionReservaEnsaioStore.BancoDescartavel(server,database))
                throw new InvalidOperationException("Validacao Production exige ambiente descartavel.");
        }
        else
        {
            if (!Off("Asaas:Production:RuntimeValidationEnabled") ||
                !AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:RuntimeEnabled"]) ||
                !AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:Operational"+capacidade+"Enabled"]) ||
                (capacidade=="Worker"&&!AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:OperationalFinancialPostingEnabled"])) ||
                remote=="account_synthetic" || server.StartsWith("(localdb)",StringComparison.OrdinalIgnoreCase) ||
                database.StartsWith("PVHSAUDE_AsaasProductionTeste_",StringComparison.OrdinalIgnoreCase) ||
                rawKey is null || !rawKey.StartsWith("$aact_prod_",StringComparison.Ordinal) || rawKey.Length<=11 ||
                rawKey.Length>512 || rawKey==TokenFicticio || !rawKey.All(c=>char.IsAsciiLetterOrDigit(c)||c is '$' or '_' or '-'))
                throw new InvalidOperationException("Escopo operacional Production incompleto.");
        }
        if(capacidade=="Ingress" && !validacao && (webhook is not {Length: >=32 and <=255} || webhook.Any(char.IsWhiteSpace) ||
            webhook.Any(char.IsControl) || webhook==AsaasProductionWebhookEnsaioStore.TokenEnsaio || webhook==rawKey))
            throw new InvalidOperationException("Token Production invalido.");
        return new(db,conta,remote,server,database,validacao,validacao?TokenFicticio:rawKey!,capacidade,
            capacidade=="Ingress"?(validacao?AsaasProductionWebhookEnsaioStore.TokenEnsaio:webhook):null);
    }

    internal string Revalidar(IConfiguration config)
    {
        var novo=Exigir(config,Validacao,Capacidade);
        if(checkout is not null) ExigirCheckout(config,checkout);
        if (Db!=novo.Db || Conta!=novo.Conta || ContaRemota!=novo.ContaRemota ||
            servidor!=novo.servidor || banco!=novo.banco ||
            !CryptographicOperations.FixedTimeEquals(digest,novo.digest) ||
            (webhookDigest is not null && (novo.webhookDigest is null || !CryptographicOperations.FixedTimeEquals(webhookDigest,novo.webhookDigest))))
            throw new InvalidOperationException("Escopo Production alterado.");
        return chave;
    }

    private void ExigirCheckout(IConfiguration config,string tipo)
    {
        if(Capacidade!="Emission"||tipo is not ("PublicCheckout" or "MensalidadeCheckout" or "SecondVia") ||
            (!Validacao&&!AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:Operational"+tipo+"Enabled"])))
            throw new InvalidOperationException("Checkout Production indisponivel.");
    }
    internal AsaasProductionRuntimeScope ComCheckout(IConfiguration config,string tipo,AsaasProductionCheckoutAuthority? autoridade=null)
    {
        ExigirCheckout(config,tipo); _=Revalidar(config);
        return new(Db,Conta,ContaRemota,servidor,banco,Validacao,chave,Capacidade,null){checkout=tipo,Autoridade=autoridade};
    }
    internal void ExigirOrigem(Guid? adesao,Guid? mensalidade,Guid? titular)
    {
        if(Autoridade is { } a&&(a.Adesao!=adesao||a.Mensalidade!=mensalidade||a.Titular!=titular))
            throw new InvalidOperationException("Origem fora da autoridade Production.");
    }
    internal async Task RevalidarAutoridadeAsync(Context ctx,IConfiguration config,CancellationToken ct)
    {
        _=Revalidar(config);
        if(Autoridade is not null) await Autoridade.ValidarAsync(ctx,ct);
    }

    internal bool TokenValido(string? token,IConfiguration config)
    {
        _=Revalidar(config);
        return Capacidade=="Ingress" && webhookDigest is not null && token is {Length: >0 and <=255} &&
            CryptographicOperations.FixedTimeEquals(webhookDigest,SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    // Pure configuration fence, invoked before any operational connection.
    // Parse raw configuration and the context separately; a context that
    // normalized an ambiguous raw declaration cannot bypass its validation.
    internal static bool AlvoOperacionalValido(string? raw,string? effective,string? server,string? database)
    {
        if(!AsaasSqlConnectionValidation.TryOperationalTarget(raw,server,database,out var declared)||declared is null||
            !AsaasSqlConnectionValidation.TryOperationalTarget(effective,server,database,out var actual)||actual is null||
            declared.ApplicationIntent!=ApplicationIntent.ReadWrite||actual.ApplicationIntent!=ApplicationIntent.ReadWrite||
            !string.Equals(declared.UserID,actual.UserID,StringComparison.Ordinal))
            return false;
        // Compare credential identity without exposing either value. Password
        // is removed only from these private builders, never from actual config.
        var declaredDigest=SHA256.HashData(Encoding.UTF8.GetBytes(declared.Password));
        var actualDigest=SHA256.HashData(Encoding.UTF8.GetBytes(actual.Password));
        try
        {
            if(!CryptographicOperations.FixedTimeEquals(declaredDigest,actualDigest))return false;
            declared.Remove("Password");actual.Remove("Password");
            return declared.EquivalentTo(actual);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(declaredDigest);
            CryptographicOperations.ZeroMemory(actualDigest);
        }
    }

    // Nao abre conexao fora do alvo exato, nao aceita fallback, attach ou certificado
    // ignorado no caminho operacional; validacao LocalDB nao carrega credencial SQL.
    internal async Task<IDbContextTransaction> AbrirAsync(Context ctx,IConfiguration config,CancellationToken ct)
    {
        _=Revalidar(config);
        if (!ctx.Database.IsSqlServer() || ctx.Database.CurrentTransaction is not null || ctx.ChangeTracker.Entries().Any())
            throw new InvalidOperationException("Escopo Production exige contexto SQL novo.");
        var connection=ctx.Database.GetDbConnection();
        if(Validacao)
        {
            // Keep the existing disposable LocalDB fixture path unchanged.
            var cs=new SqlConnectionStringBuilder(connection.ConnectionString);
            if(!string.Equals(cs.DataSource,servidor,StringComparison.OrdinalIgnoreCase)||cs.InitialCatalog!=banco||
                cs.AttachDBFilename.Length!=0||cs.FailoverPartner.Length!=0||
                !cs.IntegratedSecurity||cs.UserID.Length!=0||cs.Password.Length!=0)
                throw new InvalidOperationException("Alvo SQL Production divergente.");
        }
        else if(connection.State!=ConnectionState.Closed||
            !AlvoOperacionalValido(config.GetConnectionString("DefaultConnection"),connection.ConnectionString,servidor,banco))
            throw new InvalidOperationException("Alvo SQL Production divergente.");
        var tx=await ctx.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        try
        {
            if (!string.Equals(connection.DataSource,servidor,Validacao?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||connection.Database!=banco)
                throw new InvalidOperationException("Alvo SQL Production mudou.");
            await ctx.Database.ExecuteSqlRawAsync(
                "DECLARE @r int; EXEC @r = sp_getapplock @Resource='Asaas:Production:EnsaioReserva', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @r < 0 THROW 50011, 'Bloqueio Asaas indisponivel.', 1;",ct);
            await using var command=connection.CreateCommand();
            command.Transaction=tx.GetDbTransaction(); command.CommandTimeout=10;
            command.CommandText="SELECT Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade FROM dbo.AsaasAmbienteBanco WITH (UPDLOCK,HOLDLOCK)";
            await using var reader=await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)||reader.GetInt32(0)!=1 ||
                !AsaasDatabaseGuard.Corresponde(reader.GetString(1),reader.GetGuid(2),reader.GetGuid(3),AsaasEnvironmentPolicy.Production,Db,Conta) ||
                await reader.ReadAsync(ct))
                throw new InvalidOperationException("Marcador Production divergente.");
            await reader.DisposeAsync();
            await RevalidarAutoridadeAsync(ctx,config,ct);
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }

    // Reutiliza a validacao comercial existente sem o seletor de banco da fixture.
    // Cada snapshot e resolvido do SQL sob a mesma trava, nunca de DTO externo.
    internal async Task<AsaasProductionReferenceExpectation> SnapshotAsync(Func<Context> fabricar,IConfiguration config,
        Guid solicitacao,CancellationToken ct)
    {
        if (solicitacao==Guid.Empty) throw new InvalidOperationException("Solicitacao Production invalida.");
        _=Revalidar(config);
        await using var ctx=fabricar();
        await using var tx=await AbrirAsync(ctx,config,ct);
        var registro=await ctx.AsaasCobrancas.AsNoTracking().SingleOrDefaultAsync(x=>x.SolicitacaoId==solicitacao,ct)
            ?? throw new InvalidOperationException("Reserva Production inexistente.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if (registro.Estado!="ReconciliacaoPendente" || registro.CobrancaAsaasId is not null || registro.AtualizadoEmUtc is null)
            throw new InvalidOperationException("Reserva sem resultado incerto duravel.");
        var (cliente,titular)=await new AsaasProductionReservaEnsaioStore(ctx,Db,Conta).ValidarOrigemAsync(registro,null,ct,conciliacao:true);
        ExigirOrigem(registro.IntencaoVendaId,registro.MensalidadeId,titular);
        if (registro.Id==Guid.Empty || cliente.Id==Guid.Empty || registro.ReferenciaExterna!="pvh-"+solicitacao.ToString("N") ||
            cliente.ClienteAsaasId is not {Length: >4 and <=100} id || !id.StartsWith("cus_",StringComparison.Ordinal) ||
            !id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '-') ||
            registro.Valor<=0 || decimal.Round(registro.Valor,2)!=registro.Valor || registro.Vencimento==default ||
            registro.Meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new InvalidOperationException("Snapshot Production invalido.");
        var result=new AsaasProductionReferenceExpectation(Db,Conta,registro.Id,solicitacao,registro.MensalidadeId,
            registro.IntencaoVendaId,cliente.Id,titular,id,registro.ReferenciaExterna,registro.Valor,registro.Vencimento,registro.Meio,registro.AtualizadoEmUtc);
        await RevalidarAutoridadeAsync(ctx,config,ct); await tx.CommitAsync(ct);
        return result;
    }
}