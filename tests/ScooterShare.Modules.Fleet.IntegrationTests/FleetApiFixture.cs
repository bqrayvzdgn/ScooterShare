using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Fleet.IntegrationTests;

/// <summary>
/// The real API host running in memory against real PostgreSQL, RabbitMQ and Redis containers, shared by every test
/// in the collection. Starting it applies the Fleet migrations, so the migration itself is under test.
/// </summary>
/// <remarks>
/// Seeding at startup is switched off: Respawn empties the tables before each test, so every test runs the
/// seeder itself and starts from a known, empty state.
/// </remarks>
public sealed class FleetApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const int SeedVehicleCount = 5;

    private readonly InfrastructureFixture _infrastructure = new();

    public string PostgresConnectionString => _infrastructure.PostgresConnectionString;

    public string RedisConnectionString => _infrastructure.RedisConnectionString;

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await _infrastructure.InitializeAsync();

        // Build the host now (runs migrations, starts the Outbox processor) so the first test does not pay for it.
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
        builder.UseSetting("Fleet:Seed:VehicleCount", SeedVehicleCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // Seeded vehicles stay "unknown" here; the 1.2/1.3 tests rely on that. Placement has its own test.
        builder.UseSetting("Fleet:Seed:PlaceVehicles", "false");
    }
}

/// <summary>All Fleet tests share one running host (and therefore one PostgreSQL and one RabbitMQ container).</summary>
[CollectionDefinition(Name)]
public sealed class FleetApiTestGroup : ICollectionFixture<FleetApiFixture>
{
    public const string Name = "FleetApi";
}
