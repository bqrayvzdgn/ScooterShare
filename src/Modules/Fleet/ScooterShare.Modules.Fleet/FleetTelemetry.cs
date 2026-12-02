using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ScooterShare.Modules.Fleet;

internal static class FleetTelemetry
{
    public static readonly ActivitySource ActivitySource = new(FleetModule.TelemetryName);

    private static readonly Meter Meter = new(FleetModule.TelemetryName);

    public static readonly Counter<long> VehiclesRegistered = Meter.CreateCounter<long>(
        "fleet.vehicles.registered", unit: "{vehicle}", description: "Vehicles added to the fleet.");
}
