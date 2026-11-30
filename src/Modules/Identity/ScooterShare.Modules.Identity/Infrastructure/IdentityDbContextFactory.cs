using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScooterShare.Modules.Identity.Infrastructure;

/// <summary>
/// Used only by <c>dotnet ef migrations add</c>, which needs a way to build the context without starting the
/// whole application. The connection string is never opened: generating a migration only reads the model.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the EF Core design-time tooling through IDesignTimeDbContextFactory.")]
internal sealed class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql("Host=localhost;Database=scootershare;Username=scootershare")
            .Options;
        return new IdentityDbContext(options);
    }
}
