using System.Text.Json;

internal static class AsaasWebhookEventCatalogTests
{
    internal static bool Run()
    {
        bool all = true;
        void Check(string label, string json, AsaasWebhookCategory category, bool review)
        {
            using var doc = JsonDocument.Parse(json);
            var classified = AsaasWebhookEventCatalog.Parse(doc.RootElement);
            var pass = classified.EventId == "evt_test" &&
                classified.Category == category && classified.FinancialReviewOnly == review &&
                classified.Recognized == (category != AsaasWebhookCategory.Unknown);
            all &= pass;
            Console.WriteLine((pass ? "PASS: " : "FAIL: ") + label);
        }
        string Json(string type) => JsonSerializer.Serialize(new { id = "evt_test", @event = type });
        Check("received review", Json("PAYMENT_RECEIVED"), AsaasWebhookCategory.Payment, true);
        Check("refunded review", Json("PAYMENT_REFUNDED"), AsaasWebhookCategory.Payment, true);
        Check("payment created metadata only", Json("PAYMENT_CREATED"), AsaasWebhookCategory.Payment, false);
        Check("subscription", Json("SUBSCRIPTION_CREATED"), AsaasWebhookCategory.Subscription, false);
        Check("checkout", Json("CHECKOUT_CREATED"), AsaasWebhookCategory.Checkout, false);
        Check("automatic pix", Json("PIX_AUTOMATIC_RECURRING_PAYMENT_INSTRUCTION_CREATED"), AsaasWebhookCategory.PixAutomatic, false);
        Check("pix credits", Json("PIX_CREDIT_CREATED"), AsaasWebhookCategory.PixCredit, false);
        Check("invoices", Json("INVOICE_CREATED"), AsaasWebhookCategory.Invoice, false);
        Check("transfer", Json("TRANSFER_DONE"), AsaasWebhookCategory.Transfer, false);
        Check("bill", Json("BILL_PAID"), AsaasWebhookCategory.Bill, false);
        Check("anticipation", Json("ANTICIPATION_CREATED"), AsaasWebhookCategory.Anticipation, false);
        Check("balance block", Json("BALANCE_BLOCK_CREATED"), AsaasWebhookCategory.BalanceBlock, false);
        Check("internal movement", Json("INTERNAL_MOVEMENT_CREATED"), AsaasWebhookCategory.InternalMovement, false);
        Check("account status", Json("ACCOUNT_STATUS_BANK_ACCOUNT_INFO_APPROVED"), AsaasWebhookCategory.AccountStatus, false);
        Check("api key", Json("API_KEY_CREATED"), AsaasWebhookCategory.ApiKey, false);
        Check("mobile recharge", Json("MOBILE_PHONE_RECHARGE_CREATED"), AsaasWebhookCategory.MobileRecharge, false);
        Check("future event safe", Json("NEW_PRODUCT_CREATED"), AsaasWebhookCategory.Unknown, false);
        foreach (var bad in new[] { "{}", """{"id":"evt_test","event":"PAYMENT_\nRECEIVED"}""", """{"id":"evt_test","event":4}""", """{"id":"","event":"PAYMENT_RECEIVED"}""" })
        {
            var rejected = false;
            try { using var doc = JsonDocument.Parse(bad); AsaasWebhookEventCatalog.Parse(doc.RootElement); }
            catch (ArgumentException) { rejected = true; }
            catch (JsonException) { rejected = true; }
            all &= rejected;
            Console.WriteLine((rejected ? "PASS: " : "FAIL: ") + "malformed input blocked");
        }
        return all;
    }
}
