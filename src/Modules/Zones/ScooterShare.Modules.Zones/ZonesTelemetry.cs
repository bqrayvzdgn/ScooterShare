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

    /// <summary>Tagged with <c>source</c>; a steady <c>NotConfigured</c> count means no zones were ever imported.</summary>
    public static readonly Counter<long> Evaluations = Meter.CreateCounter<long>(
        "zones.evaluations", unit: "{evaluation}", description: "Zone rule evaluations answered.");
}
