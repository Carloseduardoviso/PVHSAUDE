using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

internal static class SandboxSqlAudit
{
    private static readonly string[] FinancialTables =
    [
        "AsaasClienteVinculo", "AsaasCobrancaVinculo",
        "AsaasEventoWebhook", "AsaasBaixaFinanceira"
    ];

    internal static string? Read(JsonElement root, string name)
    {
        var env = Environment.GetEnvironmentVariable(name.Replace(':', '_').Replace("_", "__"));
        if (!string.IsNullOrEmpty(env)) return env;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty(name, out var flat))
            return flat.ValueKind == JsonValueKind.String ? flat.GetString() : flat.ToString();
        var current = root;
        foreach (var part in name.Split(':'))
        {
            if (current.ValueKind != JsonValueKind.Object ||
                !current.TryGetProperty(part, out current)) return null;
        }
        return current.ValueKind == JsonValueKind.String ? current.GetString() : current.ToString();
    }

    internal static bool IsSandboxDatabase(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        Regex.IsMatch(name, @"(asaas.*(sandbox|homolog)|(sandbox|homolog).*asaas)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        !Regex.IsMatch(name, @"prod|principal|legacy|legado",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool IsSafe(JsonElement values, out string databaseName)
    {
        databaseName = "";
        if (Read(values,"Asaas:Environment") != "Sandbox" ||
            Read(values,"Asaas:Enabled") != "true" ||
            Read(values,"Asaas:SandboxWritesEnabled") != "false" ||
            Read(values,"Asaas:SandboxFinancialPostingEnabled") != "false" ||
            Read(values,"Asaas:SandboxWorkerEnabled") != "false" ||
            !Guid.TryParse(Read(values,"Asaas:DatabaseIdentity"),out var db) || db == Guid.Empty ||
            !Guid.TryParse(Read(values,"Asaas:Sandbox:AccountIdentity"),out var account) ||
            account == Guid.Empty)
            return false;
        var cs = Read(values,"ConnectionStrings:DefaultConnection");
        if (string.IsNullOrWhiteSpace(cs)) return false;
        try
        {
            var builder = new SqlConnectionStringBuilder(cs);
            databaseName = builder.InitialCatalog;
            return IsSandboxDatabase(databaseName) && string.IsNullOrEmpty(builder.AttachDBFilename);
        }
        catch (ArgumentException) { return false; }
    }

    internal static async Task<bool> InspectAsync(JsonElement values, CancellationToken cancellationToken)
    {
        if (!IsSafe(values, out var expectedDb)) return false;
        var dbId = Guid.Parse(Read(values,"Asaas:DatabaseIdentity")!);
        var accountId = Guid.Parse(Read(values,"Asaas:Sandbox:AccountIdentity")!);
        // Este comando e explicitamente somente leitura; nunca abre conexao nos testes offline.
        var connectionString = Read(values,"ConnectionStrings:DefaultConnection")!;
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            ApplicationIntent = ApplicationIntent.ReadOnly,
            ConnectTimeout = 5,
            Pooling = false
        };
        await using var conn = new SqlConnection(builder.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 10;
        cmd.CommandText = "SELECT DB_NAME()";
        var actualName = (string?)await cmd.ExecuteScalarAsync(cancellationToken);
        if (actualName != expectedDb || !IsSandboxDatabase(actualName)) return false;
        cmd.CommandText = "SELECT CASE WHEN OBJECT_ID('dbo.AsaasAmbienteBanco','U') IS NULL THEN 0 ELSE 1 END";
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken)) != 1) return false;
        cmd.CommandText = "SELECT [Id], [AmbienteAsaas], [DatabaseIdentity], [ContaAsaasIdentidade] FROM dbo.AsaasAmbienteBanco";
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken) ||
                reader.GetInt32(0) != 1 || reader.GetString(1) != "Sandbox" ||
                reader.GetGuid(2) != dbId || reader.GetGuid(3) != accountId ||
                await reader.ReadAsync(cancellationToken)) return false;
        }
        foreach (var table in FinancialTables)
        {
            cmd.CommandText = $"SELECT OBJECT_ID('dbo.{table}','U')";
            if (await cmd.ExecuteScalarAsync(cancellationToken) is DBNull) return false;
            cmd.CommandText = $"SELECT COUNT_BIG(*) FROM dbo.[{table}]";
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken)) != 0) return false;
        }
        return true;
    }
}
