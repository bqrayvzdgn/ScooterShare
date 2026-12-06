using Microsoft.Extensions.DependencyInjection.Extensions;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.BuildingBlocks.Infrastructure.Redis;
using ScooterShare.Telemetry.Commands;
using ScooterShare.Telemetry.Ingestion;
using ScooterShare.Telemetry.Infrastructure;
using ScooterShare.Telemetry.Mqtt;
using ScooterShare.Telemetry.Provisioning;

namespace ScooterShare.Telemetry;

internal static class TelemetryServiceRegistration
{
    public const string PostgresConnectionStringName = "Postgres";

    public static IHostApplicationBuilder AddTelemetryService(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString(PostgresConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{PostgresConnectionStringName}' is missing.");
        var redis = builder.Configuration.GetConnectionString(RedisExtensions.ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{RedisExtensions.ConnectionStringName}' is missing.");

        var services = builder.Services;
        services.AddOptions<MqttOptions>()
            .BindConfiguration(MqttOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<CommandOptions>()
            .BindConfiguration(CommandOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<IngestionOptions>()
            .BindConfiguration(IngestionOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<DeviceProvisioningOptions>()
            .BindConfiguration(DeviceProvisioningOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        // Hosted services start in registration order: migrations first, then the Outbox processor and the broker setup.
        services.AddModuleMigrations<TelemetryDbContext>();
        services.AddModuleDbContext<TelemetryDbContext>(postgres);
        services.AddDomainEventMapper<VehiclePositionChangedMapper>();
        services.AddDomainEventMapper<DeviceCommandAcknowledgedMapper>();
        services.AddDomainEventMapper<DeviceCommandExpiredMapper>();
        // Before the ingestion services: today's partition must exist when the first rows arrive.
        services.AddSingleton<TelemetryPartitionMaintenance>();
        services.AddHostedService(sp => sp.GetRequiredService<TelemetryPartitionMaintenance>());
        services.AddScooterShareRedis(builder.Configuration);

        services.AddSingleton<DynamicSecurityClient>();
        services.AddSingleton<BrokerAccessManager>();
        services.AddSingleton<BrokerBootstrapState>();
        services.AddHostedService<BrokerBootstrapService>();

        // Ingestion (2.3): MQTT subscriber → bounded queue → batch writer (PostgreSQL + Outbox, then Redis).
        services.AddSingleton<IngestionQueue>();
        services.AddSingleton<IngestionState>();
        services.AddScoped<TelemetryBatchPersister>();
        services.AddSingleton<VehicleStateCache>();
        services.AddHostedService<TelemetryBatchWriter>();
        services.AddHostedService<TelemetryIngestionService>();

        // Command gateway (2.7): device_commands table → MQTT, acks back → Outbox.
        services.AddSingleton<CommandGateway>();
        services.AddSingleton<CommandDispatcher>();
        services.AddHostedService<CommandAckListener>();
        services.AddHostedService(sp => sp.GetRequiredService<CommandDispatcher>());

        services.AddHealthChecks()
            .AddNpgSql(postgres, name: "postgres")
            .AddRedis(redis, name: "redis")
            .AddCheck<BrokerAccessHealthCheck>("broker-access")
            .AddCheck<IngestionHealthCheck>("mqtt-ingestion");

        builder.AddScooterShareMessaging(typeof(TelemetryServiceRegistration).Assembly);
        return builder;
    }
}
