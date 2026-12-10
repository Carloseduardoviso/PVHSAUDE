using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class AsaasSandboxDiagnostics
{
    private static readonly Uri Root = new("https://api-sandbox.asaas.com/v3/");

    internal static string? AuthorizedKey(JsonElement settings)
    {
        var env = SandboxSqlAudit.Read(settings, "Asaas:Environment");
        var enabled = SandboxSqlAudit.Read(settings, "Asaas:Enabled");
        var oldKey = SandboxSqlAudit.Read(settings, "Asaas:ApiKey");
        var newKey = SandboxSqlAudit.Read(settings, "Asaas:Sandbox:ApiKey");
        var prodKey = SandboxSqlAudit.Read(settings, "Asaas:Production:ApiKey");
        var key = string.IsNullOrEmpty(newKey) ? oldKey : newKey;
        if (env != "Sandbox" || enabled != "true" ||
            !string.IsNullOrEmpty(prodKey) ||
            (!string.IsNullOrEmpty(oldKey) && !string.IsNullOrEmpty(newKey) &&
                !string.Equals(oldKey, newKey, StringComparison.Ordinal)) ||
            string.IsNullOrWhiteSpace(key) || !key.StartsWith("$aact_hmlg_", StringComparison.Ordinal) ||
            SandboxSqlAudit.Read(settings, "Asaas:SandboxWritesEnabled") != "false" ||
            SandboxSqlAudit.Read(settings, "Asaas:SandboxFinancialPostingEnabled") != "false" ||
            SandboxSqlAudit.Read(settings, "Asaas:SandboxWorkerEnabled") != "false")
            return null;
        return key;
    }

    internal static HttpClient CreateClient(HttpMessageHandler? handler = null)
    {
        if (handler is null)
            handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        return new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(20) };
    }

    private static async Task<JsonDocument> GetAsync(HttpClient http, string apiKey, string path, CancellationToken ct)
    {
        // Only fixed routes constructed internally; never accept a full URL or user-supplied path.
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Root, path));
        request.Headers.TryAddWithoutValidation("access_token", apiKey);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PVHSAUDE", "1.0"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException("Consulta Sandbox recusada ou inesperada.");
        if (response.Content.Headers.ContentLength is > 1_048_576)
            throw new InvalidOperationException("Resposta Sandbox acima do limite.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 32 }, ct);
    }

    internal static async Task<bool> CheckAccountAsync(HttpClient http, JsonElement settings, CancellationToken ct)
    {
        var key = AuthorizedKey(settings);
        var expected = SandboxSqlAudit.Read(settings, "Asaas:Sandbox:RemoteAccountId");
        if (key is null || string.IsNullOrWhiteSpace(expected))
            return false;
        using var status = await GetAsync(http, key, "myAccount/status/", ct);
        if (!AccountIdentityValidator.Matches(status.RootElement, expected))
            return false;
        Console.WriteLine("PASS: identidade remota Sandbox confirmada (ID oculto).");
        return true;
    }

    internal static async Task<bool> CheckStatusAsync(HttpClient http, JsonElement settings, CancellationToken ct)
    {
        var key = AuthorizedKey(settings);
        if (key is null) return false;
        using var status = await GetAsync(http, key, "myAccount/status/", ct);
        foreach (var field in new[] { "general", "commercialInfo", "bankAccountInfo", "documentation" })
        {
            if (!status.RootElement.TryGetProperty(field, out var value) ||
                value.ValueKind != JsonValueKind.String)
                return false;
            Console.WriteLine(field + ": " + (value.GetString() == "APPROVED" ? "APPROVED" : "PENDENTE"));
        }
        using var pix = await GetAsync(http, key, "pix/addressKeys", ct);
        if (!pix.RootElement.TryGetProperty("data", out var keys) ||
            keys.ValueKind != JsonValueKind.Array) return false;
        int active = 0;
        foreach (var item in keys.EnumerateArray())
            if (item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("status", out var state) &&
                state.ValueKind == JsonValueKind.String &&
                state.GetString() == "ACTIVE") active++;
        Console.WriteLine("Chaves PIX retornadas: " + keys.GetArrayLength() + "; ativas: " + active);
        return true;
    }

    internal static bool VerifyWebhookPages(IReadOnlyList<JsonElement> pages, bool requireInactive, string? localId, out int count)
    {
        count = 0;
        if (!string.IsNullOrEmpty(localId) &&
            !Regex.IsMatch(localId, @"^(whk_|webhook_)[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant))
            return false;
        int matched = 0, enabled = 0, interrupted = 0;
        int total = 0;
        for (int n = 0; n < pages.Count; n++)
        {
            var page = pages[n];
            if (page.ValueKind != JsonValueKind.Object ||
                !page.TryGetProperty("hasMore", out var more) ||
                more.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                !page.TryGetProperty("data", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return false;
            var array = entries.EnumerateArray().ToArray();
            if ((more.ValueKind == JsonValueKind.True && array.Length == 0) ||
                (more.ValueKind == JsonValueKind.True && n == pages.Count - 1) ||
                (more.ValueKind == JsonValueKind.False && n != pages.Count - 1))
                return false;
            foreach (var item in array)
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(id.GetString()) ||
                    !item.TryGetProperty("enabled", out var en) ||
                    en.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    !item.TryGetProperty("interrupted", out var stopped) ||
                    stopped.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    !item.TryGetProperty("url", out var u) || u.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(u.GetString()))
                    return false;
                if (string.Equals(localId, id.GetString(), StringComparison.Ordinal)) matched++;
                if (en.ValueKind == JsonValueKind.True) enabled++;
                if (stopped.ValueKind == JsonValueKind.True) interrupted++;
                total++;
                if (total > 10_000) return false;
            }
        }
        if (pages.Count == 0 || (!string.IsNullOrEmpty(localId) && matched != 1))
            return false;
        count = total;
        Console.WriteLine("Webhooks: " + total + "; ativos: " + enabled + "; filas interrompidas: " + interrupted);
        return !requireInactive || (enabled == 0 && interrupted == 0);
    }

    internal static async Task<bool> CheckWebhooksAsync(HttpClient http, JsonElement settings, bool requireInactive,
        string? localId, CancellationToken ct)
    {
        var key = AuthorizedKey(settings);
        if (key is null) return false;
        var pages = new List<JsonElement>();
        int offset = 0;
        do
        {
            using var result = await GetAsync(http, key, $"webhooks?limit=100&offset={offset}", ct);
            var current = result.RootElement.Clone();
            pages.Add(current);
            if (!current.TryGetProperty("data", out var entries) ||
                entries.ValueKind != JsonValueKind.Array ||
                !current.TryGetProperty("hasMore", out var more) ||
                more.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return false;
            int length = entries.GetArrayLength();
            if (more.ValueKind == JsonValueKind.True && length == 0) return false;
            offset += length;
            if (offset > 10_000 || pages.Count > 101) return false;
            if (more.ValueKind == JsonValueKind.False) break;
        } while (true);
        return VerifyWebhookPages(pages, requireInactive, localId, out _);
    }
}
