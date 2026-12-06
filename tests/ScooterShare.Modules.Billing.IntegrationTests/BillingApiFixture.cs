using System.Collections.Concurrent;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Billing.IntegrationTests;

/// <summary>
/// The real API host running in memory against real PostgreSQL, RabbitMQ and Redis containers. Events reach the
/// Billing consumers through RabbitMQ, exactly as they will from Rentals.
/// </summary>
/// <remarks>The default-plan seed is off and the fake provider answers instantly; each test sets up its own plan and card.</remarks>
public sealed class BillingApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly InfrastructureFixture _infrastructure = new();

    public string PostgresConnectionString => _infrastructure.PostgresConnectionString;

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await _infrastructure.InitializeAsync();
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

        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", _infrastructure.PostgresConnectionString);
        builder.UseSetting("ConnectionStrings:RabbitMq", _infrastructure.RabbitMqConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", _infrastructure.RedisConnectionString);
        builder.UseSetting("Auth:Jwt:SigningKey", "integration-test-signing-key-0123456789abcdef");
        builder.UseSetting("Fleet:Seed:Enabled", "false");
        builder.UseSetting("Zones:Seed:Enabled", "false");
        builder.UseSetting("Billing:Seed:Enabled", "false");
        builder.UseSetting("Billing:FakeProvider:Latency", "00:00:00");

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ConsumedCounter>();
            services.AddConsumeObserver<ConsumedCounter>(sp => sp.GetRequiredService<ConsumedCounter>());
        });
    }
}

/// <summary>All Billing tests share one running host (and therefore one set of containers).</summary>
[CollectionDefinition(Name)]
public sealed class BillingApiTestGroup : ICollectionFixture<BillingApiFixture>
{
    public const string Name = "BillingApi";
}

/// <summary>
/// Counts finished consume attempts per message type (including copies the Inbox skipped), so a test knows a
/// redelivered copy has been handled instead of guessing with a delay.
/// </summary>
internal sealed class ConsumedCounter : IConsumeObserver
{
    private readonly ConcurrentDictionary<Type, int> _counts = new();

    public int Of<T>() => _counts.GetValueOrDefault(typeof(T));

    public Task PreConsume<T>(ConsumeContext<T> context)
        where T : class => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context)
        where T : class
    {
        _counts.AddOrUpdate(typeof(T), 1, (_, count) => count + 1);
        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception)
        where T : class => Task.CompletedTask;
}
