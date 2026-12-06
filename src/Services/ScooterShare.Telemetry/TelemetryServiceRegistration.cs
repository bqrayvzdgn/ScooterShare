using Microsoft.Extensions.DependencyInjection.Extensions;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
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

        var services = builder.Services;
        services.AddOptions<MqttOptions>()
            .BindConfiguration(MqttOptions.SectionName)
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

        services.AddSingleton<DynamicSecurityClient>();
        services.AddSingleton<BrokerAccessManager>();
        services.AddSingleton<BrokerBootstrapState>();
        services.AddHostedService<BrokerBootstrapService>();

        services.AddHealthChecks()
            .AddNpgSql(postgres, name: "postgres")
            .AddCheck<BrokerAccessHealthCheck>("broker-access");

        builder.AddScooterShareMessaging(typeof(TelemetryServiceRegistration).Assembly);
        return builder;
    }
}
