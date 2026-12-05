using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.BuildingBlocks.Infrastructure.Redis;
using ScooterShare.Modules.Fleet.Features.GetNearbyVehicles;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Infrastructure.Geo;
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

    /// <summary>The assembly the host scans for this module's integration event consumers.</summary>
    public static Assembly Assembly => typeof(FleetModule).Assembly;

    public static IHostApplicationBuilder AddFleetModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<FleetGeoOptions>()
            .BindConfiguration(FleetGeoOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(o => o.DefaultRadiusM <= o.MaxRadiusM, "Fleet:Geo:DefaultRadiusM may not exceed MaxRadiusM.")
            .ValidateOnStart();
        services.AddOptions<FleetSeedOptions>()
            .BindConfiguration(FleetSeedOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Hosted services start in registration order: migrations, the seed, the Redis map rebuild, then the
        // Outbox processor.
        services.AddModuleMigrations<FleetDbContext>();
        services.AddHostedService<FleetSeedService>();
        services.AddHostedService<GeoIndexRebuildService>();
        services.AddModuleDbContext<FleetDbContext>(postgres, npgsql => npgsql.UseNetTopologySuite());
        services.AddDomainEventMapper<VehicleRegisteredMapper>();
        services.AddDomainEventMapper<VehicleStateChangedMapper>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<FleetSeeder>();

        services.AddScooterShareRedis(builder.Configuration);
        services.AddSingleton<FleetGeoIndex>();
        services.AddScoped<VehicleGeoProjection>();
        services.AddScoped<PostGisNearbyVehicles>();
        services.AddScoped<GetNearbyVehiclesHandler>();

        return builder;
    }

    /// <summary>Maps <c>GET /vehicles/nearby</c>. There is no "add vehicle" endpoint yet: vehicles are only seeded (K16).</summary>
    public static IEndpointRouteBuilder MapFleetEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
