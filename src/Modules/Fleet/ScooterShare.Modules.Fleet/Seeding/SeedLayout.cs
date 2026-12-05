using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Fleet.Seeding;

/// <summary>
/// Deterministic positions and battery levels for seeded vehicles: the same vehicle number always lands on the
/// same spot, so a restart or a second instance produces the same map and tests can predict it.
/// </summary>
internal static class SeedLayout
{
    /// <summary>The golden angle, in radians: successive points never line up, so the disc fills evenly.</summary>
    private static readonly double GoldenAngle = Math.PI * (3 - Math.Sqrt(5));

    /// <summary>Metres per degree of latitude; good enough for laying out demo data over a few kilometres.</summary>
    private const double MetresPerDegreeLat = 111_320;

    private const int MinBatteryPct = 40;
    private const int BatteryPctSpan = 61;
    private const int BatteryStep = 37;

    /// <summary>
    /// Point <paramref name="number"/> (1-based) of <paramref name="count"/> on a "sunflower" spiral inside a disc of
    /// radius <paramref name="spreadM"/> around <paramref name="center"/>.
    /// </summary>
    public static GeoPoint Spread(GeoPoint center, int spreadM, int number, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, number);

        var distanceM = spreadM * Math.Sqrt((number - 0.5) / count);
        var angle = number * GoldenAngle;
        var northM = distanceM * Math.Cos(angle);
        var eastM = distanceM * Math.Sin(angle);

        // A degree of longitude shrinks towards the poles by cos(latitude).
        var lat = center.Lat + (northM / MetresPerDegreeLat);
        var lon = center.Lon + (eastM / (MetresPerDegreeLat * Math.Cos(center.Lat * Math.PI / 180)));
        return new GeoPoint(lat, lon);
    }

    /// <summary>A varied but repeatable charge between 40 and 100 percent.</summary>
    public static int Battery(int number) => MinBatteryPct + (number * BatteryStep % BatteryPctSpan);
}
