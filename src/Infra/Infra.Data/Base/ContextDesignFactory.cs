using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Infra.Auth.Interface;
using Infra.Auth;
using PVHSAUDE.Infra.Auth;

namespace Infra.Data.Base;

// Design-time factory for EF Core tooling. Uses the API configuration and permits
// environment variables or user secrets to override the connection string.
public sealed class ContextDesignFactory : IDesignTimeDbContextFactory<Context>
{
    private const string SchemaEnsaio = "--asaas-production-schema-ensaio";

    public Context CreateDbContext(string[] args)
    {
        // Seletor deliberado de scaffolding/fixture. Nao le appsettings, variaveis
        // de conexao ou user secrets; seletores semelhantes mas invalidos falham.
        if (args.Any(x => x.StartsWith(SchemaEnsaio, StringComparison.OrdinalIgnoreCase)))
        {
            const string prefix = "PVHSAUDE_AsaasProductionTeste_";
            if (args.Length != 2 || args[0] != SchemaEnsaio ||
                !args[1].StartsWith(prefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(args[1][prefix.Length..], "N", out var guid) || guid == Guid.Empty)
                throw new InvalidOperationException("Schema de ensaio exige LocalDB GUID descartavel.");
            var isolated = new SqlConnectionStringBuilder
            {
                DataSource = @"(localdb)\MSSQLLocalDB",
                InitialCatalog = args[1],
                IntegratedSecurity = true,
                TrustServerCertificate = true,
                ConnectTimeout = 20
            };
            var isolatedOptions = new DbContextOptionsBuilder<Context>().UseSqlServer(isolated.ConnectionString).Options;
            return new Context(isolatedOptions, new DesignAccount());
        }
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? "Development";
        var apiDirectory = FindApiDirectory();
        var builder = new ConfigurationBuilder()
            .SetBasePath(apiDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile($"appsettings.{environment}.json", optional: true);
        if (environment.Equals("Development", StringComparison.OrdinalIgnoreCase))
            builder.AddUserSecrets("PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418");
        var configuration = builder
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                $"DefaultConnection is not configured for environment '{environment}'.");

        var options = new DbContextOptionsBuilder<Context>()
            .UseSqlServer(connectionString)
            .Options;
        return new Context(options, new DesignAccount());
    }

    private static string FindApiDirectory()
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory != null)
        {
            var directApi = Path.Combine(directory.FullName, "Api", "appsettings.json");
            if (File.Exists(directApi))
                return Path.GetDirectoryName(directApi)!;

            var sourceApi = Path.Combine(directory.FullName, "src", "Api", "appsettings.json");
            if (File.Exists(sourceApi))
                return Path.GetDirectoryName(sourceApi)!;

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find the PVHSAUDE API configuration directory.");
    }

    private sealed class DesignAccount : IAccount
    {
        public ProfileManager Current => throw new InvalidOperationException("Design-time only.");
        public Access Access => throw new InvalidOperationException("Design-time only.");
    }
}
