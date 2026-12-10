using System.Security.Cryptography;
using System.Text.RegularExpressions;

internal static class SandboxWebhookPolicy
{
    internal static bool ValidToken(string? token, string? apiKey = null) =>
        !string.IsNullOrWhiteSpace(token) && token.Length is >= 32 and <= 255 &&
        !token.Any(char.IsWhiteSpace) &&
        !string.Equals(token, apiKey, StringComparison.Ordinal);

    internal static bool ValidTunnelUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url) &&
        Regex.IsMatch(url, @"^https://[a-z0-9-]+\.trycloudflare\.com$",
            RegexOptions.CultureInvariant);

    internal static bool ValidAlertEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) &&
        email.Length <= 254 &&
        Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$",
            RegexOptions.CultureInvariant);

    internal static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(48);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    }

    internal static bool CanPrepareRegistration(string? url, string? email, string? token, string? apiKey,
        bool isolatedReceiver, bool listComplete, int existingWebhookCount)
    {
        return ValidTunnelUrl(url) && ValidAlertEmail(email) && ValidToken(token,apiKey) &&
            !string.IsNullOrWhiteSpace(apiKey) &&
            apiKey.StartsWith("$aact_hmlg_",StringComparison.Ordinal) &&
            isolatedReceiver && listComplete && existingWebhookCount == 0;
    }

    internal static string[] AllowedEvents =>
        ["PAYMENT_RECEIVED","PAYMENT_CONFIRMED","PAYMENT_REFUNDED","PAYMENT_REFUND_IN_PROGRESS"];
}
