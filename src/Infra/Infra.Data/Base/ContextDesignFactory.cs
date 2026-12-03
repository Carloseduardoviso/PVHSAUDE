using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PVHSAUDE.Infra.Auth.Interface;
using Infra.Auth;
using PVHSAUDE.Infra.Auth;

namespace Infra.Data.Base;

// Design-time only. Never uses application configuration or production credentials.
public sealed class ContextDesignFactory : IDesignTimeDbContextFactory<Context>
{
    public Context CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<Context>()
            .UseSqlServer("Server=127.0.0.1,1;Database=PVHSAUDE_DesignOnly;Integrated Security=True;Connect Timeout=1;TrustServerCertificate=True")
            .Options;
        return new Context(options, new DesignAccount());
    }

    private sealed class DesignAccount : IAccount
    {
        public ProfileManager Current => throw new InvalidOperationException("Design-time only.");
        public Access Access => throw new InvalidOperationException("Design-time only.");
    }
}
