using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ScooterShare.Modules.Fleet;

internal static class FleetTelemetry
{
    public static readonly ActivitySource ActivitySource = new(FleetModule.TelemetryName);

    private static readonly Meter Meter = new(FleetModule.TelemetryName);

    public static readonly Counter<long> VehiclesRegistered = Meter.CreateCounter<long>(
        "fleet.vehicles.registered", unit: "{vehicle}", description: "Vehicles added to the fleet.");

    /// <summary>A steady rise means Redis is down and every nearby search is hitting PostgreSQL.</summary>
    public static readonly Counter<long> NearbyFallbacks = Meter.CreateCounter<long>(
        "fleet.nearby.fallbacks", unit: "{request}", description: "Nearby searches answered by PostGIS because Redis was unavailable.");
}
