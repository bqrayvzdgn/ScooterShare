using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ScooterShare.Modules.Zones;

internal static class ZonesTelemetry
{
    public static readonly ActivitySource ActivitySource = new(ZonesModule.TelemetryName);

    private static readonly Meter Meter = new(ZonesModule.TelemetryName);

    /// <summary>Tagged with <c>outcome</c>: imported, unchanged or invalid.</summary>
    public static readonly Counter<long> Imports = Meter.CreateCounter<long>(
        "zones.imports", unit: "{import}", description: "geofencing_zones.json imports attempted.");
}
