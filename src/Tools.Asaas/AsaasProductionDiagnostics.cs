using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class AsaasProductionDiagnostics
{
    internal static readonly Uri Endpoint = new("https://api.asaas.com/v3/myAccount/status/");
    internal static readonly string[] Flags = [
        "SandboxWritesEnabled", "SandboxCheckoutEnabled", "SandboxPublicCheckoutEnabled",
        "SandboxMensalidadeCheckoutEnabled", "SandboxSegundaViaBeneficiarioEnabled",
        "SandboxWebhooksEnabled", "SandboxFinancialPostingEnabled", "SandboxWorkerEnabled",
        "SandboxReadProbeEnabled"
    ];
    internal static async Task<bool> RunAsync(Func<string,string?> read, HttpClient http, CancellationToken ct)
    {
        var key = read("Asaas__Production__ApiKey");
        var account = read("Asaas__Production__RemoteAccountId");
        if (read("Asaas__Environment") != "Production" || read("Asaas__Enabled") != "false" ||
            !string.IsNullOrEmpty(read("Asaas__ApiKey")) || !string.IsNullOrEmpty(read("Asaas__Sandbox__ApiKey")) ||
            Flags.Any(f => read("Asaas__" + f) != "false") ||
            key is null || !Regex.IsMatch(key, @"^\$aact_prod_[A-Za-z0-9_$-]+$") ||
            account is null || !Regex.IsMatch(account, @"^[A-Za-z0-9_-]{1,150}$") ||
            !Guid.TryParse(read("Asaas__DatabaseIdentity"), out var db) || db == Guid.Empty ||
            !Guid.TryParse(read("Asaas__Production__AccountIdentity"), out var ac) || ac == Guid.Empty || db == ac)
            return false;
        using var req = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        req.Headers.Add("access_token", key);
        req.Headers.UserAgent.ParseAdd("PVHSAUDE/1.0");
        using var response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK) return false;
        await response.Content.LoadIntoBufferAsync(65536, ct);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        if (!AccountIdentityValidator.Matches(doc.RootElement, account)) return false;
        var approved = true;
        foreach (var field in new[] { "commercialInfo", "bankAccountInfo", "documentation", "general" })
        {
            if (!doc.RootElement.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String)
                return false;
            var ok = value.GetString() == "APPROVED";
            approved &= ok;
            Console.WriteLine(field + ": " + (ok ? "APPROVED" : "NAO APROVADO"));
        }
        Console.WriteLine("PASS: identidade remota Production confirmada; conta " + (approved ? "aprovada" : "nao aprovada") + "; nenhuma escrita.");
        return true;
    }
}
