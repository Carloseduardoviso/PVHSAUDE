using System.Text.Json;
using System.Text.RegularExpressions;

internal static class AccountIdentityValidator
{
    internal static bool Matches(JsonElement response, string? expected)
    {
        if (response.ValueKind != JsonValueKind.Object ||
            !response.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.String)
            return false;

        var value = id.GetString();
        return !string.IsNullOrWhiteSpace(value) &&
            !string.IsNullOrWhiteSpace(expected) &&
            expected.Length <= 150 &&
            Regex.IsMatch(expected, "^[A-Za-z0-9_-]+$") &&
            string.Equals(value, expected, StringComparison.Ordinal);
    }
}
