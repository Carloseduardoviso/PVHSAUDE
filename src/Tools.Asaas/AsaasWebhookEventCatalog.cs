using System.Text.Json;
using System.Text.RegularExpressions;

// Catalogo de classificacao, NAO concede autorizacao para baixa financeira.
internal enum AsaasWebhookCategory
{
    Unknown, Payment, Subscription, Checkout, PixAutomatic, PixCredit,
    Invoice, Transfer, Bill, Anticipation, BalanceBlock, InternalMovement,
    AccountStatus, ApiKey, MobileRecharge
}
internal readonly record struct AsaasWebhookClassification(
    string EventId, string EventType, AsaasWebhookCategory Category,
    bool FinancialReviewOnly, bool Recognized);
internal static class AsaasWebhookEventCatalog
{
    private static readonly (string Prefix, AsaasWebhookCategory Category)[] Prefixes =
    [
        ("PAYMENT_", AsaasWebhookCategory.Payment),
        ("SUBSCRIPTION_", AsaasWebhookCategory.Subscription),
        ("CHECKOUT_", AsaasWebhookCategory.Checkout),
        ("PIX_AUTOMATIC_", AsaasWebhookCategory.PixAutomatic),
        ("PIX_CREDIT_", AsaasWebhookCategory.PixCredit),
        ("INVOICE_", AsaasWebhookCategory.Invoice),
        ("TRANSFER_", AsaasWebhookCategory.Transfer),
        ("BILL_", AsaasWebhookCategory.Bill),
        ("ANTICIPATION_", AsaasWebhookCategory.Anticipation),
        ("BALANCE_BLOCK_", AsaasWebhookCategory.BalanceBlock),
        ("INTERNAL_MOVEMENT_", AsaasWebhookCategory.InternalMovement),
        ("ACCOUNT_STATUS_", AsaasWebhookCategory.AccountStatus),
        ("API_KEY_", AsaasWebhookCategory.ApiKey),
        ("MOBILE_PHONE_RECHARGE_", AsaasWebhookCategory.MobileRecharge)
    ];
    // Revisao financeira exige confirmacao independente da API e da conta.
    private static readonly HashSet<string> ReviewEvents = new(StringComparer.Ordinal)
    {
        "PAYMENT_CONFIRMED", "PAYMENT_RECEIVED",
        "PAYMENT_REFUNDED", "PAYMENT_REFUND_IN_PROGRESS"
    };
    internal static AsaasWebhookClassification Parse(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) throw new ArgumentException("Payload webhook invalido.");
        var id = Read(payload, "id", 150);
        var type = Read(payload, "event", 100);
        if (!Regex.IsMatch(type, @"\A[A-Z][A-Z0-9_]*\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Tipo de evento invalido.");
        var category = Prefixes.FirstOrDefault(p => type.StartsWith(p.Prefix, StringComparison.Ordinal)).Category;
        // Eventos de categorias desconhecidas podem ser catalogados sem executar negocios.
        return new(id, type, category, ReviewEvents.Contains(type), category != AsaasWebhookCategory.Unknown);
    }
    private static string Read(JsonElement payload, string key, int max)
    {
        if (!payload.TryGetProperty(key, out var element) || element.ValueKind != JsonValueKind.String)
            throw new ArgumentException("Campo webhook obrigatorio ausente.");
        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > max || value.Any(char.IsControl))
            throw new ArgumentException("Campo webhook invalido.");
        return value;
    }
}
