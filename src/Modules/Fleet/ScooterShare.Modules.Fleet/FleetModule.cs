using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Seeding;

namespace ScooterShare.Modules.Fleet;

/// <summary>
/// The only public type of the module (CLAUDE.md): the host calls <see cref="AddFleetModule"/> and
/// <see cref="MapFleetEndpoints"/> and knows nothing else about the inside.
/// </summary>
public static class FleetModule
{
    /// <summary>Name of the module's <c>ActivitySource</c> and <c>Meter</c>; the host registers it with OpenTelemetry.</summary>
    public const string TelemetryName = "ScooterShare.Fleet";

    /// <summary>The assembly the host scans for this module's integration event consumers (none yet).</summary>
    public static Assembly Assembly => typeof(FleetModule).Assembly;

    public static IHostApplicationBuilder AddFleetModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<FleetSeedOptions>()
            .BindConfiguration(FleetSeedOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Hosted services start in registration order: migrations, then the seed, then the Outbox processor.
        services.AddModuleMigrations<FleetDbContext>();
        services.AddHostedService<FleetSeedService>();
        services.AddModuleDbContext<FleetDbContext>(postgres);
        services.AddDomainEventMapper<VehicleRegisteredMapper>();
        services.AddDomainEventMapper<VehicleStateChangedMapper>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<FleetSeeder>();

        return builder;
    }

    /// <summary>Step 1.2 has no endpoints (vehicles are only seeded, K16); 1.4 adds <c>GET /vehicles/nearby</c>.</summary>
    public static IEndpointRouteBuilder MapFleetEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
