using System.Text.Json;
using System.Text.RegularExpressions;

internal static class SandboxConfigurationPolicy
{
    internal static readonly string[] ManagedKeys =
    [
        "Asaas:ApiKey", "Asaas:Sandbox:ApiKey", "Asaas:Enabled",
        "Asaas:Environment", "Asaas:SandboxReadProbeEnabled",
        "Asaas:SandboxWritesEnabled", "Asaas:SandboxFinancialPostingEnabled",
        "Asaas:SandboxWorkerEnabled"
    ];

    internal static bool IsSandboxKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        key.StartsWith("$aact_hmlg_", StringComparison.Ordinal) &&
        key.Length <= 512 && !key.Any(char.IsWhiteSpace);

    internal static bool CanConfigure(JsonElement current, string? newKey)
    {
        if (!IsSandboxKey(newKey)) return false;
        var oldKey = SandboxSqlAudit.Read(current,"Asaas:ApiKey");
        var separate = SandboxSqlAudit.Read(current,"Asaas:Sandbox:ApiKey");
        var production = SandboxSqlAudit.Read(current,"Asaas:Production:ApiKey");
        if (!string.IsNullOrWhiteSpace(production)) return false;
        if (!string.IsNullOrEmpty(oldKey) && !IsSandboxKey(oldKey)) return false;
        if (!string.IsNullOrEmpty(separate) && !IsSandboxKey(separate)) return false;
        if (!string.IsNullOrEmpty(oldKey) && !string.IsNullOrEmpty(separate) &&
            !string.Equals(oldKey,separate,StringComparison.Ordinal)) return false;
        var environment = SandboxSqlAudit.Read(current,"Asaas:Environment");
        if (!string.IsNullOrWhiteSpace(environment) && environment != "Sandbox") return false;
        return true;
    }

    internal static Dictionary<string, object?> PrepareUpdate(JsonElement current, string key)
    {
        if (!CanConfigure(current,key))
            throw new InvalidOperationException("Configuracao Sandbox bloqueada.");
        var dictionary = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (current.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in current.EnumerateObject())
                dictionary[property.Name] = property.Value.Clone();
        }
        // Manter apenas o slot Sandbox explicito. O slot legado e eliminado para
        // nao deixar credencial divergente que possa ser selecionada acidentalmente.
        dictionary.Remove("Asaas:ApiKey");
        dictionary["Asaas:Sandbox:ApiKey"] = key;
        dictionary["Asaas:Enabled"] = "true";
        dictionary["Asaas:Environment"] = "Sandbox";
        dictionary["Asaas:SandboxReadProbeEnabled"] = "true";
        dictionary["Asaas:SandboxWritesEnabled"] = "false";
        dictionary["Asaas:SandboxFinancialPostingEnabled"] = "false";
        dictionary["Asaas:SandboxWorkerEnabled"] = "false";
        return dictionary;
    }

    internal static bool IsReady(JsonElement settings)
    {
        var keyOld = SandboxSqlAudit.Read(settings,"Asaas:ApiKey");
        var keyNew = SandboxSqlAudit.Read(settings,"Asaas:Sandbox:ApiKey");
        var key = !string.IsNullOrEmpty(keyNew) ? keyNew : keyOld;
        if (SandboxSqlAudit.Read(settings,"Asaas:Enabled") != "true" ||
            SandboxSqlAudit.Read(settings,"Asaas:Environment") != "Sandbox" ||
            !string.IsNullOrEmpty(SandboxSqlAudit.Read(settings,"Asaas:Production:ApiKey")) ||
            !IsSandboxKey(key) ||
            (!string.IsNullOrEmpty(keyOld) && !IsSandboxKey(keyOld)) ||
            (!string.IsNullOrEmpty(keyNew) && !IsSandboxKey(keyNew)) ||
            (!string.IsNullOrEmpty(keyOld) && !string.IsNullOrEmpty(keyNew) &&
                !string.Equals(keyOld,keyNew,StringComparison.Ordinal)))
            return false;
        foreach (var flag in new[] { "SandboxWritesEnabled","SandboxFinancialPostingEnabled","SandboxWorkerEnabled" })
            if (SandboxSqlAudit.Read(settings,"Asaas:"+flag) != "false") return false;
        var db = SandboxSqlAudit.Read(settings,"Asaas:DatabaseIdentity");
        var account = SandboxSqlAudit.Read(settings,"Asaas:Sandbox:AccountIdentity");
        if (!Guid.TryParse(db,out var databaseId) || databaseId == Guid.Empty ||
            !Guid.TryParse(account,out var accountId) || accountId == Guid.Empty ||
            accountId == databaseId)
            return false;
        var remote = SandboxSqlAudit.Read(settings,"Asaas:Sandbox:RemoteAccountId");
        if (string.IsNullOrEmpty(remote) ||
            !Regex.IsMatch(remote,@"^[A-Za-z0-9_-]{4,150}$", RegexOptions.CultureInvariant))
            return false;
        var token = SandboxSqlAudit.Read(settings,"Asaas:WebhookAuthToken");
        return !string.IsNullOrEmpty(token) && token.Length is >= 32 and <= 255 &&
            !token.Any(char.IsWhiteSpace) && !string.Equals(token,key,StringComparison.Ordinal);
    }
}
