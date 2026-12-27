using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;

if (args.Length == 1 && args[0] == "testar-backup-restore-runner")
    return SqlBackupRestoreFixtureRunnerTests.Run() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-backup-restore-fixture")
    return SqlBackupRestoreFixturePolicyTests.Run() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-catalogo-webhooks")
    return AsaasWebhookEventCatalogTests.Run() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-cliente-producao")
    return await AsaasProductionReadClientTests.RunAsync() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-sql-producao")
    return AsaasProductionSqlAuditTests.Run() ? 0 : 1;
if (args.Length == 1 && args[0] == "auditar-sql-producao")
{
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ok = await AsaasProductionSqlAudit.RunAsync(Environment.GetEnvironmentVariable, timeout.Token);
        Console.WriteLine(ok ? "PASS: identidade SQL Production confirmada; somente leitura." : "BLOQUEADO: identidade SQL nao confirmada.");
        return ok ? 0 : 2;
    }
    catch (Exception)
    {
        Console.WriteLine("BLOQUEADO: auditoria SQL indisponivel; nenhum segredo exibido.");
        return 2;
    }
}

if (args.Length == 1 && args[0] == "testar-producao")
    return await AsaasProductionDiagnosticsTests.RunAsync() ? 0 : 1;
if (args.Length == 1 && args[0] == "diagnosticar-producao")
{
    try
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return await AsaasProductionDiagnostics.RunAsync(Environment.GetEnvironmentVariable, http, timeout.Token) ? 0 : 2;
    }
    catch (Exception)
    {
        Console.WriteLine("BLOQUEADO: diagnostico Production indisponivel; nenhum segredo exibido.");
        return 2;
    }
}

if (args.Length == 2 && args[0] == "regressao-offline")
    return await RegressionSuite.RunAsync(args[1]) ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-webhook")
    return SandboxWebhookTests.Run() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-configuracao")
    return SandboxConfigurationTests.Run() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-diagnosticos")
    return await AsaasSandboxDiagnosticsTests.RunAsync() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-auditoria-sql")
    return SandboxSqlAuditTests.Run() ? 0 : 1;
if (args.Length == 1 && args[0] == "testar-identidade")
    return AccountIdentityTests.Run() ? 0 : 1;
if (args.Length == 2 && args[0] == "testar-pacote")
    return PackageValidatorTests.Run(args[1]) ? 0 : 1;
if (args.Length == 2 && args[0] == "preparar-token-webhook")
{
    if (args[1] != "--criar-local")
        return 2;
    var path = SandboxWebhookTokenStore.DefaultPath;
    if (!SandboxWebhookTokenStore.CreateIfAbsent(path))
    {
        Console.WriteLine("BLOQUEADO: token local nao foi validado/criado.");
        return 2;
    }
    Console.WriteLine("PASS: token do receptor presente no perfil local (valor oculto).");
    return 0;
}
if (args.Length == 2 && args[0] == "verificar-configuracao")
{
    try
    {
        using var file = JsonDocument.Parse(File.ReadAllText(args[1]));
        var ok = SandboxConfigurationPolicy.IsReady(file.RootElement);
        Console.WriteLine(ok ? "PASS: configuracao Sandbox pronta (nao equivale a homologacao externa)." :
            "BLOQUEADO: configuracao Sandbox incompleta ou insegura.");
        return ok ? 0 : 2;
    }
    catch (Exception)
    {
        Console.WriteLine("BLOQUEADO: nao foi possivel validar a configuracao.");
        return 2;
    }
}
if (args.Length == 3 && args[0] == "diagnosticar-sandbox")
{
    try
    {
        using var config = JsonDocument.Parse(File.ReadAllText(args[1]));
        using var http = AsaasSandboxDiagnostics.CreateClient();
        var ok = args[2] switch
        {
            "identidade" => await AsaasSandboxDiagnostics.CheckAccountAsync(http,config.RootElement,CancellationToken.None),
            "situacao" => await AsaasSandboxDiagnostics.CheckStatusAsync(http,config.RootElement,CancellationToken.None),
            "webhooks" => await AsaasSandboxDiagnostics.CheckWebhooksAsync(http,config.RootElement,false,null,CancellationToken.None),
            "webhooks-inativos" => await AsaasSandboxDiagnostics.CheckWebhooksAsync(http,config.RootElement,true,null,CancellationToken.None),
            _ => false
        };
        Console.WriteLine(ok ? "PASS: diagnostico Sandbox somente leitura." : "BLOQUEADO: diagnostico Sandbox nao aprovado.");
        return ok ? 0 : 2;
    }
    catch (Exception)
    {
        Console.WriteLine("BLOQUEADO: diagnostico interrompido; nenhum segredo foi exibido.");
        return 2;
    }
}
if (args.Length >= 2 && args[0] == "auditar-sql")
{
    try
    {
        using var config = JsonDocument.Parse(File.ReadAllText(args[1]));
        if (!SandboxSqlAudit.IsSafe(config.RootElement, out _))
        {
            Console.WriteLine("BLOQUEADO: ambiente SQL nao isolado.");
            return 2;
        }
        if (args.Length == 3 && args[2] == "--consultar-sql")
        {
            bool ok = await SandboxSqlAudit.InspectAsync(config.RootElement, CancellationToken.None);
            Console.WriteLine(ok ? "PASS: auditoria SQL somente leitura." : "BLOQUEADO: marcador ou inventario SQL invalido.");
            return ok ? 0 : 2;
        }
        if (args.Length != 2) return 2;
        Console.WriteLine("PASS: configuracao de banco isolado; SQL nao consultado.");
        return 0;
    }
    catch (Exception)
    {
        Console.WriteLine("BLOQUEADO: auditoria indisponivel; nenhuma escrita executada.");
        return 2;
    }
}
if (args.Length is < 2 or > 4 || args[0] != "validar-pacote")
{
    Console.WriteLine("Uso: validar-pacote <repositorio> [sql] [manifesto] | testar-identidade");
    return 2;
}
try
{
    var reference = Path.Combine(args[1], "docs", "sql", "AsaasAmbienteSegregacao-REVISAR-NAO-EXECUTAR.sql");
    var sql = args.Length >= 3 ? args[2] : reference;
    var manifest = args.Length == 4 ? args[3] : null;
    return PackageValidator.Validate(reference, sql, manifest) ? 0 : 2;
}
catch (Exception)
{
    Console.Error.WriteLine("BLOQUEADO: nao foi possivel validar o pacote.");
    return 2;
}

internal static class PackageValidator
{
    internal static bool Validate(string reference, string sql, string? manifest)
    {
        var expected = File.ReadAllBytes(reference);
        var actual = File.ReadAllBytes(sql);
        var hash = Convert.ToHexString(SHA256.HashData(actual));
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(expected), SHA256.HashData(actual)))
            return false;
        var text = System.Text.Encoding.UTF8.GetString(actual);
        if (!text.Contains("20261210201456_AsaasAmbienteSegregacao", StringComparison.Ordinal) ||
            !text.Contains("[__EFMigrationsHistory]", StringComparison.Ordinal) ||
            !Regex.IsMatch(text, @"\bBEGIN\s+TRANSACTION\s*;", RegexOptions.IgnoreCase) ||
            !Regex.IsMatch(text, @"\bCOMMIT\s*;", RegexOptions.IgnoreCase) ||
            !text.Contains("CK_AsaasAmbienteBanco_Ambiente") ||
            !text.Contains("CK_AsaasAmbienteBanco_Identidade") ||
            Regex.IsMatch(text, @"\b(?:DROP|CREATE|BACKUP)\s+DATABASE\b|INSERT\s+INTO\s+(?:\[dbo\]\.)?\[?AsaasAmbienteBanco\]?\s*\(", RegexOptions.IgnoreCase))
            return false;
        if (!SqlPackagePolicy.IsAllowed(text))
            return false;
        if (manifest is null)
        {
            Console.WriteLine("BLOQUEADO: manifesto DBA ausente.");
            return false;
        }
        using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest));
        var m = doc.RootElement;
        string? S(string key) => m.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool B(string key) => m.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
        var name = S("bancoDestino") ?? "";
        var valid = S("ambiente") == "Sandbox" &&
            new[] { "bancoAprovado", "backupVerificado", "inventarioLegadoAprovado", "aprovacaoDba", "janelaAprovada" }.All(B) &&
            Regex.IsMatch(name, @"^[A-Za-z0-9_]{8,128}$") &&
            Regex.IsMatch(name, @"asaas.*(sandbox|homolog)|(sandbox|homolog).*asaas", RegexOptions.IgnoreCase) &&
            !Regex.IsMatch(name, @"prod|principal|legacy|legado", RegexOptions.IgnoreCase) &&
            name == S("backupBancoOrigem") &&
            Guid.TryParse(S("databaseIdentity"), out var db) && db != Guid.Empty &&
            Guid.TryParse(S("accountIdentity"), out var account) && account != Guid.Empty && account != db &&
            Regex.IsMatch(S("backupSha256") ?? "", @"^[0-9A-Fa-f]{64}$") &&
            Regex.IsMatch(S("backupVerificadoPor") ?? "", @"^[A-Za-z0-9_.-]{3,80}$") &&
            DateTimeOffset.TryParseExact(S("backupVerificadoEmUtc"), "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _) &&
            Regex.IsMatch(S("aprovacaoId") ?? "", @"^[A-Za-z0-9_.-]{4,80}$") &&
            string.Equals(S("sqlSha256"), hash, StringComparison.OrdinalIgnoreCase);
        Console.WriteLine(valid ? "PASS: manifesto e pacote conferidos; nenhuma execucao SQL." : "BLOQUEADO: manifesto invalido.");
        return valid;
    }
}
