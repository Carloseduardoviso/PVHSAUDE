using Microsoft.Data.SqlClient;

internal static class AsaasProductionSqlAudit
{
    internal static bool TryConfiguration(Func<string,string?> read, out Guid db, out Guid account, out string connection)
    {
        db = account = Guid.Empty;
        connection = "";
        if (read("Asaas__Environment") != "Production" || read("Asaas__Enabled") != "false" ||
            AsaasProductionDiagnostics.Flags.Any(f => read("Asaas__"+f) != "false") ||
            !Guid.TryParse(read("Asaas__DatabaseIdentity"), out db) || db == Guid.Empty ||
            !Guid.TryParse(read("Asaas__Production__AccountIdentity"), out account) || account == Guid.Empty || db == account)
            return false;
        try
        {
            var b = new SqlConnectionStringBuilder(read("ConnectionStrings__DefaultConnection"));
            if (b.InitialCatalog != "PVHSAUDE" || !string.IsNullOrEmpty(b.AttachDBFilename)) return false;
            b.ApplicationIntent = ApplicationIntent.ReadOnly;
            b.ConnectTimeout = 5;
            b.Pooling = false;
            connection = b.ConnectionString;
            return true;
        }
        catch (ArgumentException) { return false; }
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
