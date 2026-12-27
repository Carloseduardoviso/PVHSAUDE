using Microsoft.Data.SqlClient;
using PVHSAUDE.Shared;

internal static class AsaasProductionSqlAudit
{
    private static readonly HashSet<string> ForbiddenOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        "AttachDBFilename", "FailoverPartner", "HostNameInCertificate",
        "ServerCertificate", "NetworkLibrary", "UserInstance", "ServerSPN",
        "FailoverPartnerSPN"
    };

    internal static bool TryConfiguration(Func<string,string?> read, out Guid db, out Guid account, out string connection)
    {
        db = account = Guid.Empty;
        connection = "";
        if (read("Asaas__Environment") != "Production" || read("Asaas__Enabled") != "false" ||
            AsaasProductionDiagnostics.Flags.Any(f => read("Asaas__"+f) != "false") ||
            !Guid.TryParseExact(read("Asaas__DatabaseIdentity"), "D", out var candidateDb) || candidateDb == Guid.Empty ||
            !Guid.TryParseExact(read("Asaas__Production__AccountIdentity"), "D", out var candidateAccount) ||
            candidateAccount == Guid.Empty || candidateDb == candidateAccount)
            return false;

        var server = read("Asaas__Production__DatabaseServer");
        var database = read("Asaas__Production__DatabaseName");
        if (server is not { Length: > 0 and <= 256 } || server.Trim() != server ||
            server.Any(char.IsControl) || server.StartsWith("(localdb)",StringComparison.OrdinalIgnoreCase) ||
            database != "PVHSAUDE")
            return false;

        try
        {
            if (!AsaasSqlConnectionValidation.TryParseConnection(read("ConnectionStrings__DefaultConnection"),out var b) ||
                b is null || !AsaasSqlConnectionValidation.TlsSqlValido(b) ||
                b.DataSource != server || b.InitialCatalog != database ||
                b.Keys.Cast<string>().Any(key => b.ShouldSerialize(key) &&
                    ForbiddenOverrides.Contains(string.Concat(key.Where(char.IsLetterOrDigit)))))
                return false;
            b.ApplicationIntent = ApplicationIntent.ReadOnly;
            b.ConnectTimeout = 5;
            b.Pooling = false;
            // Publish validated identities/connection only after every guard.
            connection = b.ConnectionString;
            db = candidateDb;
            account = candidateAccount;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException or NotSupportedException)
        {
            return false;
        }
    }

    internal static async Task<bool> RunAsync(Func<string,string?> read, CancellationToken ct)
    {
        if (!TryConfiguration(read, out var db, out var account, out var cs)) return false;
        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 10;
        cmd.CommandText = "SELECT DB_NAME()";
        if ((string?)await cmd.ExecuteScalarAsync(ct) != "PVHSAUDE") return false;
        cmd.CommandText = "SELECT Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade FROM dbo.AsaasAmbienteBanco";
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) && r.GetInt32(0)==1 && r.GetString(1)=="Production" &&
            r.GetGuid(2)==db && r.GetGuid(3)==account && !await r.ReadAsync(ct);
    }
}
