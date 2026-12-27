using System.Data;
using System.Security.Cryptography;
using System.Text;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Recibo consultivo recente, sem chave, sem autorizacao de baixa e sem construcao publica.</summary>
public sealed class AsaasSandboxFinanceiroObservacao
{
    public AsaasCobrancaResumo Pagamento { get; }
    private readonly AsaasSandboxFinanceiroScope scope;
    private readonly long inicio;
    private readonly TimeProvider tempo;
    internal AsaasSandboxFinanceiroObservacao(AsaasCobrancaResumo pagamento, AsaasSandboxFinanceiroScope scope, long inicio, TimeProvider tempo)
    {
        Pagamento = pagamento;
        this.scope = scope;
        this.inicio = inicio;
        this.tempo = tempo;
    }

    internal void ExigirVigente(IConfiguration config, AsaasSandboxFinanceiroScope esperado)
    {
        scope.ExigirMesmo(esperado);
        scope.Revalidar(config);
        // Tempo monotono inclui GET de identidade/pagamento e espera de locks.
        var idade = tempo.GetElapsedTime(inicio);
        if (idade < TimeSpan.Zero || idade > TimeSpan.FromSeconds(30))
            throw new InvalidOperationException("Observacao financeira Sandbox expirada.");
    }
}

/// <summary>Identidade de conta/banco e vinculo de credencial, nunca serializado ou logado.</summary>
internal sealed class AsaasSandboxFinanceiroScope
{
    internal Guid Db { get; }
    internal Guid Conta { get; }
    internal string ContaRemota { get; }
    private readonly byte[] chaveDigest;

    private AsaasSandboxFinanceiroScope(Guid db, Guid conta, string remota, string chave)
    {
        Db = db;
        Conta = conta;
        ContaRemota = remota;
        chaveDigest = SHA256.HashData(Encoding.UTF8.GetBytes(chave));
    }

    internal static AsaasSandboxFinanceiroScope Exigir(IConfiguration config) => ExigirCore(config, emissao:false);
    internal static AsaasSandboxFinanceiroScope ExigirEmissao(IConfiguration config) => ExigirCore(config, emissao:true);

    private static AsaasSandboxFinanceiroScope ExigirCore(IConfiguration config,bool emissao)
    {
        AsaasEnvironmentPolicy.Validate(config);
        var remote = config["Asaas:Sandbox:RemoteAccountId"];
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            config["Asaas:Environment"] != AsaasEnvironmentPolicy.Sandbox ||
            !config.GetValue<bool>(emissao ? "Asaas:SandboxWritesEnabled" : "Asaas:SandboxWebhooksEnabled") ||
            !Guid.TryParse(config["Asaas:DatabaseIdentity"], out var db) || db == Guid.Empty ||
            !Guid.TryParse(config["Asaas:Sandbox:AccountIdentity"], out var conta) || conta == Guid.Empty || conta == db ||
            remote is not { Length: > 0 and <= 150 } ||
            !remote.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new InvalidOperationException("Identidade financeira Sandbox incompleta.");
        var key = AsaasApiRequestPolicy.ExigirChaveSandbox(config);
        if (!key.StartsWith("$aact_hmlg_", StringComparison.Ordinal) ||
            key.Length <= "$aact_hmlg_".Length ||
            key.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '$' or '_' or '-')))
            throw new InvalidOperationException("Credencial financeira Sandbox invalida.");
        return new(db, conta, remote, key);
    }

    internal void ExigirMesmo(AsaasSandboxFinanceiroScope outro)
    {
        if (Db != outro.Db || Conta != outro.Conta || ContaRemota != outro.ContaRemota ||
            !CryptographicOperations.FixedTimeEquals(chaveDigest, outro.chaveDigest))
            throw new InvalidOperationException("Escopo financeiro Sandbox alterado.");
    }

    internal void Revalidar(IConfiguration config) => ExigirMesmo(Exigir(config));
    internal void RevalidarEmissao(IConfiguration config) => ExigirMesmo(ExigirEmissao(config));

    internal async Task VerificarBancoAsync(Context db, CancellationToken ct)
    {
        if (!db.Database.IsSqlServer())
            throw new InvalidOperationException("Identidade financeira exige SQL Server.");
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = connection.CreateCommand();
            var tx = db.Database.CurrentTransaction;
            command.Transaction = tx?.GetDbTransaction();
            command.CommandTimeout = 10;
            command.CommandText = tx is null
                ? "SELECT Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade FROM dbo.AsaasAmbienteBanco"
                : "SELECT Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade FROM dbo.AsaasAmbienteBanco WITH (UPDLOCK,HOLDLOCK)";
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct) || reader.GetInt32(0) != 1 ||
                !AsaasDatabaseGuard.Corresponde(reader.GetString(1), reader.GetGuid(2), reader.GetGuid(3),
                    AsaasEnvironmentPolicy.Sandbox, Db, Conta) || await reader.ReadAsync(ct))
                throw new InvalidOperationException("Marcador financeiro Sandbox divergente.");
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            throw new InvalidOperationException("Marcador financeiro Sandbox indisponivel.");
        }
        finally
        {
            if (opened) await db.Database.CloseConnectionAsync();
        }
    }

    internal static bool MesmoVinculoComercial(AsaasCobrancaVinculo a, AsaasCobrancaVinculo b) =>
        a.Id == b.Id && a.AmbienteAsaas == b.AmbienteAsaas && a.SolicitacaoId == b.SolicitacaoId &&
        a.MensalidadeId == b.MensalidadeId && a.IntencaoVendaId == b.IntencaoVendaId &&
        a.ReferenciaExterna == b.ReferenciaExterna && a.Valor == b.Valor && a.Vencimento == b.Vencimento &&
        a.Meio == b.Meio && a.QuantidadeParcelas == b.QuantidadeParcelas &&
        a.ParcelamentoAsaasId == b.ParcelamentoAsaasId && a.ValorOriginal == b.ValorOriginal &&
        a.VersaoPoliticaParcelamento == b.VersaoPoliticaParcelamento;

    internal static bool MesmoVinculo(AsaasCobrancaVinculo a, AsaasCobrancaVinculo b) =>
        MesmoVinculoComercial(a,b) && a.CobrancaAsaasId == b.CobrancaAsaasId &&
        a.Estado == b.Estado && a.AtualizadoEmUtc == b.AtualizadoEmUtc;

    internal static bool MesmoEvento(AsaasEventoWebhook a, AsaasEventoWebhook b) =>
        a.EventoId == b.EventoId && a.AmbienteAsaas == b.AmbienteAsaas && a.Tipo == b.Tipo &&
        a.CobrancaAsaasId == b.CobrancaAsaasId && a.RecebidoEmUtc == b.RecebidoEmUtc &&
        a.ProcessadoEmUtc == b.ProcessadoEmUtc;
}