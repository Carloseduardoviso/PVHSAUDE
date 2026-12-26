using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Ensaio somente em LocalDB descartavel GUID com marcador Production. Nao registrado
/// no DI, sem rota, configuracao ativa, payload bruto, fila ou efeito financeiro.
/// A tabela e criada apenas pela fixture. Token publico sintetico nao e credencial real.
/// </summary>
public sealed class AsaasProductionWebhookEnsaioStore(Context db, Guid databaseIdentity, Guid accountIdentity)
{
    private const string TokenEnsaio = "PVHSAUDE_TESTE_WEBHOOK_PRODUCTION_NAO_SECRET_2026";
    private const int MaxBytes = 32768;

    private static bool TokenValido(string? recebido)
    {
        if (recebido is null || recebido.Length is < 1 or > 255) return false;
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(TokenEnsaio)),
            SHA256.HashData(Encoding.UTF8.GetBytes(recebido)));
    }

    private static string Texto(JsonElement obj, string nome, int max)
    {
        if (obj.ValueKind != JsonValueKind.Object ||
            !obj.TryGetProperty(nome, out var value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > max)
            throw new ArgumentException("Campo de evento invalido.");
        return text;
    }

    private static string Identificador(JsonElement obj, string prefixo, int max)
    {
        var id = Texto(obj, "id", max);
        if (!id.StartsWith(prefixo, StringComparison.Ordinal) || id.Length <= prefixo.Length ||
            !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Identificador de evento invalido.");
        return id;
    }

    private static void ExigirAmbiente(JsonElement obj)
    {
        if (obj.TryGetProperty("environment", out var field) &&
            (field.ValueKind != JsonValueKind.String || field.GetString() != AsaasEnvironmentPolicy.Production))
            throw new ArgumentException("Ambiente de evento divergente.");
    }

    private static void Add(DbCommand command, string name, string value, int size)
    {
        var p = command.CreateParameter();
        p.ParameterName = name;
        p.DbType = DbType.String;
        p.Size = size;
        p.Value = value;
        command.Parameters.Add(p);
    }

    /// <summary>
    /// Retorna true apenas para novo recibo; false para reentrega identica.
    /// Conflito exige revisao, nenhum resultado aprova baixa, estorno ou reprocessamento.
    /// </summary>
    public Task<bool> ReceberAsync(string? token, ReadOnlyMemory<byte> payload, CancellationToken ct) =>
        ReceberCoreAsync(token, payload, enfileirar: false, ct);

    /// <summary>Confirma recibo e fila financeira de ensaio somente apos o mesmo commit.</summary>
    public Task<bool> ReceberEEnfileirarAsync(string? token, ReadOnlyMemory<byte> payload, CancellationToken ct) =>
        ReceberCoreAsync(token, payload, enfileirar: true, ct);

    private async Task<bool> ReceberCoreAsync(string? token, ReadOnlyMemory<byte> payload, bool enfileirar,
        CancellationToken ct)
    {
        if (!TokenValido(token))
            throw new InvalidOperationException("Token sintetico invalido.");
        if (payload.Length is < 1 or > MaxBytes)
            throw new ArgumentException("Payload de ensaio excede limite.");
        using var document = JsonDocument.Parse(payload.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
        var root = document.RootElement;
        // Fingerprint existente rejeita duplicatas inclusive em objetos aninhados.
        var hash = AsaasWebhookFingerprint.Calculate(root);
        var id = Identificador(root, "evt_", 150);
        var tipo = Texto(root, "event", 100);
        if (!AsaasEventoFinanceiroPolicy.EventoSuportado(tipo) ||
            !root.TryGetProperty("payment", out var payment) || payment.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Evento fora do escopo do ensaio.");
        var cobranca = Identificador(payment, "pay_", 100);
        ExigirAmbiente(root);
        ExigirAmbiente(payment);

        // Guard/lock do ensaio ja existente comprova destino descartavel e marcador dentro da
        // mesma transacao. Nao usa tabelas Sandbox nem o inbox financeiro legado.
        var guard = new AsaasProductionReservaEnsaioStore(db, databaseIdentity, accountIdentity);
        await using var tx = await guard.AbrirAsync(ct);
        var connection = db.Database.GetDbConnection();
        var existe = false;
        await using (var select = connection.CreateCommand())
        {
            select.Transaction = tx.GetDbTransaction();
            select.CommandTimeout = 10;
            select.CommandText = """
                SELECT EventoId, Tipo, CobrancaId, PayloadHash
                FROM dbo.AsaasProductionEventoEnsaio WITH (UPDLOCK,HOLDLOCK)
                WHERE EventoId = @id;
                """;
            Add(select, "@id", id, 150);
            await using var reader = await select.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                if (!string.Equals(reader.GetString(0), id, StringComparison.Ordinal) ||
                    !string.Equals(reader.GetString(1), tipo, StringComparison.Ordinal) ||
                    !string.Equals(reader.GetString(2), cobranca, StringComparison.Ordinal) ||
                    !string.Equals(reader.GetString(3), hash, StringComparison.Ordinal) ||
                    await reader.ReadAsync(ct))
                    throw new AsaasWebhookIdConflitanteException();
                existe = true;
            }
        }

        if (!existe)
        {
            await using var insert = connection.CreateCommand();
            insert.Transaction = tx.GetDbTransaction();
            insert.CommandTimeout = 10;
            insert.CommandText = """
                INSERT INTO dbo.AsaasProductionEventoEnsaio (EventoId, Tipo, CobrancaId, PayloadHash)
                VALUES (@id, @tipo, @cobranca, @hash);
                """;
            Add(insert, "@id", id, 150);
            Add(insert, "@tipo", tipo, 100);
            Add(insert, "@cobranca", cobranca, 100);
            Add(insert, "@hash", hash, 64);
            if (await insert.ExecuteNonQueryAsync(ct) != 1)
                throw new InvalidOperationException("Recibo sintetico nao inserido.");
        }
        var filaNova = enfileirar && await new AsaasProductionFilaEnsaioStore(db, databaseIdentity, accountIdentity)
            .EnfileirarNaTransacaoAsync(tx, id, exigeLedger: true, ct);
        await tx.CommitAsync(ct);
        return !existe || filaNova;
    }
}