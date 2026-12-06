using System.Reflection;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.Modules.Fleet;
using ScooterShare.Modules.Billing;
using ScooterShare.Modules.Identity;
using ScooterShare.Modules.Zones;

namespace ScooterShare.Api;

/// <summary>
/// The single place where the modular monolith is composed.
/// </summary>
/// <remarks>
/// Module registration pattern: every module exposes exactly one public static class
/// (e.g. <c>FleetModule</c>) with two extension methods:
/// <list type="bullet">
/// <item><c>AddFleetModule(IHostApplicationBuilder)</c> — registers DbContext, handlers, consumers, options.</item>
/// <item><c>MapFleetEndpoints(IEndpointRouteBuilder)</c> — maps the module's HTTP endpoints.</item>
/// </list>
/// Everything else inside the module is <c>internal</c>. Each module also exposes the name of its
/// <c>ActivitySource</c>/<c>Meter</c> (<c>ScooterShare.&lt;Module&gt;</c>) so OpenTelemetry collects them.
/// </remarks>
internal static class Modules
{
    public static readonly string[] ActivitySourceAndMeterNames =
    [
        "ScooterShare.Api",
        MessagingTelemetry.Name,
        IdentityModule.TelemetryName,
        FleetModule.TelemetryName,
        ZonesModule.TelemetryName,
        BillingModule.TelemetryName,
    ];

    /// <summary>Module assemblies scanned for integration event consumers.</summary>
    public static readonly Assembly[] Assemblies =
    [
        IdentityModule.Assembly,
        FleetModule.Assembly,
        ZonesModule.Assembly,
        BillingModule.Assembly,
    ];

    public static IHostApplicationBuilder AddModules(this IHostApplicationBuilder builder)
    {
        builder.AddIdentityModule();
        builder.AddFleetModule();
        builder.AddZonesModule();
        builder.AddBillingModule();
        return builder;
    }

    public static IEndpointRouteBuilder MapModules(this IEndpointRouteBuilder app)
    {
        app.MapIdentityEndpoints();
        app.MapFleetEndpoints();
        app.MapZonesEndpoints();
        app.MapBillingEndpoints();
        return app;
    }
}
