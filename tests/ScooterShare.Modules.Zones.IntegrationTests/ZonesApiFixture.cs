using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Zones.IntegrationTests;

/// <summary>
/// The real API host running in memory against real PostgreSQL/PostGIS, RabbitMQ and Redis containers. Starting it
/// applies the Zones migration, so the schema (geometry column, GiST index) is under test too.
/// </summary>
/// <remarks>The startup seed is off: Respawn empties the tables before each test, and the seed has its own test.</remarks>
public sealed class ZonesApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly InfrastructureFixture _infrastructure = new();

    public string PostgresConnectionString => _infrastructure.PostgresConnectionString;

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await _infrastructure.InitializeAsync();

        // Build the host now (runs migrations) so the first test does not pay for it.
        _ = Services;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _infrastructure.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // "Testing" keeps appsettings.Development.json (with its local-machine connection strings) out of the way.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", _infrastructure.PostgresConnectionString);
        builder.UseSetting("ConnectionStrings:RabbitMq", _infrastructure.RabbitMqConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", _infrastructure.RedisConnectionString);
        builder.UseSetting("Auth:Jwt:SigningKey", "integration-test-signing-key-0123456789abcdef");
        builder.UseSetting("Fleet:Seed:Enabled", "false");
        builder.UseSetting("Zones:Seed:Enabled", "false");
    }
}

/// <summary>All Zones tests share one running host (and therefore one set of containers).</summary>
[CollectionDefinition(Name)]
public sealed class ZonesApiTestGroup : ICollectionFixture<ZonesApiFixture>
{
    public const string Name = "ZonesApi";
}
