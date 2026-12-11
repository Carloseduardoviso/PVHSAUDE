using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

internal sealed class AsaasProductionReadClient(HttpClient http, Func<string,string?> read)
{
    private static readonly Uri StatusUri = new("https://api.asaas.com/v3/myAccount/status/");
    private const int MaxBytes = 65536;
    internal static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
        return new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(20) };
    }
    internal static bool ValidConfiguration(Func<string,string?> read)
    {
        var key = read("Asaas__Production__ApiKey");
        var id = read("Asaas__Production__RemoteAccountId");
        if (read("Asaas__Environment") != "Production" || read("Asaas__Enabled") != "false" ||
            !string.IsNullOrEmpty(read("Asaas__ApiKey")) ||
            !string.IsNullOrEmpty(read("Asaas__Sandbox__ApiKey")) ||
            AsaasProductionDiagnostics.Flags.Any(flag => read("Asaas__" + flag) != "false") ||
            string.IsNullOrEmpty(key) || !key.StartsWith("$aact_prod_", StringComparison.Ordinal) ||
            key.Length <= "$aact_prod_".Length || key.Any(char.IsWhiteSpace) ||
            string.IsNullOrEmpty(id) || id.Length > 150 ||
            !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ||
            !Guid.TryParse(read("Asaas__DatabaseIdentity"), out var database) || database == Guid.Empty ||
            !Guid.TryParse(read("Asaas__Production__AccountIdentity"), out var account) ||
            account == Guid.Empty || account == database)
            return false;
        return true;
    }
    internal async Task<JsonDocument?> ReadAccountStatusAsync(CancellationToken ct)
    {
        if (!ValidConfiguration(read)) return null;
        using var req = new HttpRequestMessage(HttpMethod.Get, StatusUri);
        req.Headers.TryAddWithoutValidation("access_token", read("Asaas__Production__ApiKey"));
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("PVHSAUDE", "1.0"));
        using var response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK ||
            response.Content.Headers.ContentLength is > MaxBytes) return null;
        await response.Content.LoadIntoBufferAsync(MaxBytes, ct);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct),
            new JsonDocumentOptions { MaxDepth = 32 });
        if (!AccountIdentityValidator.Matches(doc.RootElement, read("Asaas__Production__RemoteAccountId")))
            return null;
        foreach(var field in new[] { "commercialInfo","bankAccountInfo","documentation","general" })
            if (!doc.RootElement.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String)
                return null;
        return JsonDocument.Parse(doc.RootElement.GetRawText());
    }
}
