using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScooterShare.Modules.Zones.Infrastructure;

/// <summary>
/// Used only by <c>dotnet ef migrations add</c>, which needs a way to build the context without starting the
/// whole application. The connection string is never opened: generating a migration only reads the model.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the EF Core design-time tooling through IDesignTimeDbContextFactory.")]
internal sealed class ZonesDbContextFactory : IDesignTimeDbContextFactory<ZonesDbContext>
{
    public ZonesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ZonesDbContext>()
            .UseNpgsql("Host=localhost;Database=scootershare;Username=scootershare", npgsql => npgsql.UseNetTopologySuite())
            .Options;
        return new ZonesDbContext(options);
    }
}
