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
    public Context CreateDbContext(string[] args)
    {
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
