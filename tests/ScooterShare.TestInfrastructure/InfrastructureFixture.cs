using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace ScooterShare.TestInfrastructure;

/// <summary>
/// Starts real PostgreSQL (with PostGIS) and RabbitMQ containers once per test collection.
/// </summary>
/// <remarks>
/// Testcontainers in one paragraph: the library talks to the local Docker daemon, pulls the image if
/// needed, starts a container on a random free host port and waits until it is ready (here: until the
/// database accepts connections / the broker is up). The test then uses the generated connection string.
/// When the fixture is disposed the container is removed; a helper container ("Ryuk") also cleans up
/// if the test process crashes. The images match deploy/docker-compose.yml, so tests run against the same
/// versions as local development. Use it from a test project as an xUnit collection fixture:
/// <c>[CollectionDefinition] class X : ICollectionFixture&lt;InfrastructureFixture&gt;</c>.
/// </remarks>
public sealed class InfrastructureFixture : IAsyncLifetime
{
    public const string PostgresImage = "postgis/postgis:17-3.5";
    public const string RabbitMqImage = "rabbitmq:4-management";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(PostgresImage)
        .WithDatabase("scootershare")
        .WithUsername("scootershare")
        .WithPassword("scootershare")
        .Build();

    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder(RabbitMqImage)
        .WithUsername("scootershare")
        .WithPassword("scootershare")
        .Build();

    public string PostgresConnectionString => _postgres.GetConnectionString();

    /// <summary><c>amqp://user:pass@host:port/</c>, the format the RabbitMq connection string uses.</summary>
    public string RabbitMqConnectionString => _rabbitMq.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        // Both containers start in parallel; the first run pulls the images and takes longer.
        await Task.WhenAll(_postgres.StartAsync(), _rabbitMq.StartAsync());
    }

    public async ValueTask DisposeAsync()
    {
        await _rabbitMq.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
