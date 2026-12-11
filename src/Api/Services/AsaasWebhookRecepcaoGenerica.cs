using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Recepcao generica isolada; exclusivamente Sandbox sob opt-in independente.</summary>
public sealed class AsaasWebhookRecepcaoGenerica(Context db, IConfiguration config)
{
    public bool Requisitada => config.GetValue<bool>("Asaas:Sandbox:AllEventsInboxEnabled");
    public bool Habilitado => Requisitada &&
        config.GetValue<bool>("Asaas:Enabled") &&
        config["Asaas:Environment"] == "Sandbox" &&
        config.GetValue<bool>("Asaas:SandboxWebhooksEnabled") &&
        !string.IsNullOrEmpty(config["Asaas:WebhookAuthToken"]) &&
        TryKey(config["Asaas:Sandbox:WebhookInboxEncryptionKey"], out _);

    private static bool TryKey(string? text, out byte[] key)
    {
        key = [];
        try
        {
            if (string.IsNullOrEmpty(text)) return false;
            key = Convert.FromBase64String(text);
            return key.Length == 32;
        }
        catch (FormatException) { return false; }
    }

    internal static (string Id, string Event, string Category) Classify(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) throw new ArgumentException("JSON invalido.");
        static string Read(JsonElement root, string key, int limit)
        {
            if (!root.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.String)
                throw new ArgumentException("Campo obrigatorio ausente.");
            var value = field.GetString() ?? "";
            if (value.Length is 0 or > 150 || value.Length > limit ||
                value.Any(char.IsControl) || string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Campo invalido.");
            return value;
        }
        var id = Read(payload, "id", 150);
        var tipo = Read(payload, "event", 100);
        if (!Regex.IsMatch(tipo, @"\A[A-Z][A-Z0-9_]*\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Tipo de webhook invalido.");
        var prefixos = new (string prefixo, string categoria)[]
        {
            ("PAYMENT_","Payment"), ("SUBSCRIPTION_","Subscription"),
            ("CHECKOUT_","Checkout"), ("PIX_AUTOMATIC_","PixAutomatic"),
            ("PIX_CREDIT_","PixCredit"), ("INVOICE_","Invoice"),
            ("TRANSFER_","Transfer"), ("BILL_","Bill"),
            ("ANTICIPATION_","Anticipation"), ("BALANCE_BLOCK_","BalanceBlock"),
            ("INTERNAL_MOVEMENT_","InternalMovement"), ("ACCOUNT_STATUS_","AccountStatus"),
            ("API_KEY_","ApiKey"), ("MOBILE_PHONE_RECHARGE_","MobileRecharge")
        };
        var categoria = prefixos.FirstOrDefault(x => tipo.StartsWith(x.prefixo, StringComparison.Ordinal)).categoria ?? "Unknown";
        foreach(var element in new[] { payload })
            if (element.TryGetProperty("environment", out var env) &&
                (env.ValueKind != JsonValueKind.String || env.GetString() != "Sandbox"))
            throw new ArgumentException("Ambiente divergente.");
        if (payload.TryGetProperty("payment", out var payment) &&
            payment.ValueKind == JsonValueKind.Object &&
            payment.TryGetProperty("environment", out var paymentEnv) &&
            (paymentEnv.ValueKind != JsonValueKind.String || paymentEnv.GetString() != "Sandbox"))
            throw new ArgumentException("Ambiente de pagamento divergente.");
        return (id, tipo, categoria);
    }

    internal static string Encrypt(byte[] key, string id, string tipo, byte[] payload)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[payload.Length];
        var tag = new byte[16];
        var aad = Encoding.UTF8.GetBytes("Sandbox|" + id + "|" + tipo);
        using (var aes = new AesGcm(key, 16))
            aes.Encrypt(nonce, payload, cipher, tag, aad);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    public async Task<bool> ReceberAsync(JsonElement payload, CancellationToken ct)
    {
        if (!Habilitado) throw new InvalidOperationException("Recepcao generica desabilitada.");
        var (id, tipo, categoria) = Classify(payload);
        if (!TryKey(config["Asaas:Sandbox:WebhookInboxEncryptionKey"], out var key))
            throw new InvalidOperationException("Chave de recepcao indisponivel.");
        var bytes = Encoding.UTF8.GetBytes(payload.GetRawText());
        if (bytes.Length > 32768) throw new ArgumentException("Payload excede limite.");
        // Estavel para whitespace/ordem de campos, mas rejeita chaves JSON duplicadas.
        var hash = AsaasWebhookFingerprint.Calculate(payload);
        var registro = new AsaasEventoRecepcao(id, tipo, categoria, hash,
            Encrypt(key, id, tipo, bytes));
        db.AsaasEventosRecepcao.Add(registro);
        // Mesma unidade de SaveChanges: inbox e fila confirmadas juntas no SQL Server.
        var fila = new AsaasEventoFila(id);
        db.AsaasEventosFila.Add(fila);
        try
        {
            await db.SaveChangesAsync(ct);
            db.Entry(registro).State = EntityState.Detached;
            db.Entry(fila).State = EntityState.Detached;
            return true;
        }
        catch (DbUpdateException ex) when (Duplicado(ex))
        {
            db.Entry(registro).State = EntityState.Detached;
            db.Entry(fila).State = EntityState.Detached;
            var existente = await db.AsaasEventosRecepcao.AsNoTracking()
                .Where(e => e.EventoId == id)
                .Select(e => e.PayloadHash).SingleOrDefaultAsync(ct);
            if (existente == hash) return false;
            throw new AsaasWebhookIdConflitanteException();
        }
    }
    private static bool Duplicado(DbUpdateException ex)
    {
        for(var error=ex.InnerException; error is not null; error=error.InnerException)
            if (error is Microsoft.Data.SqlClient.SqlException sql && sql.Number is 2601 or 2627)
                return true;
        return false;
    }
}

public sealed class AsaasWebhookIdConflitanteException : Exception { }
