using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.TestInfrastructure;
using Xunit;

namespace ScooterShare.Modules.Identity.IntegrationTests;

/// <summary>
/// The real API host running in memory against real PostgreSQL and RabbitMQ containers, shared by every test
/// in the collection. Starting it also applies the Identity migrations, so the migration itself is under test.
/// </summary>
/// <remarks>
/// WebApplicationFactory in one paragraph: it builds the application exactly as <c>Program.cs</c> does, but
/// swaps Kestrel for an in-memory server. <c>CreateClient()</c> then returns an <see cref="HttpClient"/> whose
/// requests go through the full middleware pipeline (authentication, routing, endpoints) without a network port.
/// </remarks>
public sealed class IdentityApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SigningKey = "integration-test-signing-key-0123456789abcdef";

    private readonly InfrastructureFixture _infrastructure = new();

    public string PostgresConnectionString => _infrastructure.PostgresConnectionString;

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
        // Only used by the /health check, which these tests never call; nothing connects to it at startup.
        builder.UseSetting("ConnectionStrings:Redis", _infrastructure.RedisConnectionString);
        builder.UseSetting("Auth:Jwt:SigningKey", SigningKey);
    }
}
