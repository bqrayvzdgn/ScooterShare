using System.Globalization;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.Telemetry.Ingestion;
using ScooterShare.Telemetry.Provisioning;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// The real Telemetry host running in memory against real PostgreSQL, RabbitMQ and Mosquitto containers. Starting
/// it applies the migration and sets up the broker roles, so both are under test too.
/// </summary>
public sealed class TelemetryServiceFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ServiceUsername = "telemetry";
    public const string ServicePassword = "integration-test-telemetry-password";
    public const string ProvisioningSecret = "integration-test-provisioning-secret-0123456789";

    private readonly InfrastructureFixture _infrastructure = new();
    private readonly MosquittoContainer _mosquitto = new();
    private FleetSideBus? _fleetBus;

    public string PostgresConnectionString => _infrastructure.PostgresConnectionString;

    public string RedisConnectionString => _infrastructure.RedisConnectionString;

    /// <summary>Publishes as the monolith would; started once the containers are up.</summary>
    public FleetSideBus FleetBus => _fleetBus ?? throw new InvalidOperationException("The fixture is not initialized.");

    public string MqttHost => _mosquitto.Host;

    public int MqttPort => _mosquitto.Port;

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await Task.WhenAll(_infrastructure.InitializeAsync().AsTask(), _mosquitto.StartAsync());
        _fleetBus = await FleetSideBus.StartAsync(_infrastructure.RabbitMqConnectionString, CancellationToken.None);

        // Build the host now (migrations, Outbox processor, broker bootstrap) and wait until the broker roles exist.
        var state = Services.GetRequiredService<BrokerBootstrapState>();
        await Eventually.UntilAsync(
            _ => Task.FromResult(state.IsReady),
            ready => ready,
            CancellationToken.None,
            because: "the Telemetry service should set up the broker roles at startup");

        // ...and until ingestion is subscribed: before that the broker drops device messages (NoMatchingSubscribers).
        await WaitUntilIngestionListensAsync(CancellationToken.None);
    }

    public Task WaitUntilIngestionListensAsync(CancellationToken cancellationToken)
    {
        var ingestion = Services.GetRequiredService<IngestionState>();
        return Eventually.UntilAsync(
            _ => Task.FromResult(ingestion.IsListening),
            listening => listening,
            cancellationToken,
            because: "the Telemetry service should subscribe to device telemetry");
    }

    public override async ValueTask DisposeAsync()
    {
        if (_fleetBus is not null)
        {
            await _fleetBus.DisposeAsync();
        }

        await base.DisposeAsync();
        await _mosquitto.DisposeAsync();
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
        builder.UseSetting("Mqtt:Host", _mosquitto.Host);
        builder.UseSetting("Mqtt:Port", _mosquitto.Port.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("Mqtt:AdminUsername", MosquittoContainer.AdminUsername);
        builder.UseSetting("Mqtt:AdminPassword", MosquittoContainer.AdminPassword);
        builder.UseSetting("Mqtt:ServiceUsername", ServiceUsername);
        builder.UseSetting("Mqtt:ServicePassword", ServicePassword);
        builder.UseSetting("Devices:ProvisioningSecret", ProvisioningSecret);

        // Short command timings so resend and expiry happen within a test's patience (production: 3 s, 200 ms).
        builder.UseSetting("Telemetry:Commands:ResendInterval", "00:00:00.300");
        builder.UseSetting("Telemetry:Commands:PollInterval", "00:00:00.050");

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ConsumedCounter>();
            services.AddConsumeObserver<ConsumedCounter>(sp => sp.GetRequiredService<ConsumedCounter>());
        });
    }
}

/// <summary>All Telemetry tests share one running host and one set of containers.</summary>
[CollectionDefinition(Name)]
public sealed class TelemetryServiceTestGroup : ICollectionFixture<TelemetryServiceFixture>
{
    public const string Name = "TelemetryService";
}
