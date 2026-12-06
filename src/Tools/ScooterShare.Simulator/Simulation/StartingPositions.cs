namespace ScooterShare.Simulator.Simulation;

/// <summary>Where a scooter seen for the first time is parked.</summary>
internal static class StartingPositions
{
    /// <summary>Metres per degree of latitude; accurate enough over a few kilometres.</summary>
    public const double MetresPerDegreeLat = 111_320;

    /// <summary>
    /// A uniformly random point in the disc of radius <paramref name="spreadM"/> around the centre. The square root
    /// spreads points evenly over the area instead of bunching them in the middle.
    /// </summary>
    public static (double Lat, double Lon) RandomPointInDisc(double centerLat, double centerLon, double spreadM, Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        var distanceM = spreadM * Math.Sqrt(random.NextDouble());
        var angle = 2 * Math.PI * random.NextDouble();
        var northM = distanceM * Math.Cos(angle);
        var eastM = distanceM * Math.Sin(angle);

        // A degree of longitude shrinks towards the poles by cos(latitude).
        var lat = centerLat + (northM / MetresPerDegreeLat);
        var lon = centerLon + (eastM / (MetresPerDegreeLat * Math.Cos(centerLat * Math.PI / 180)));
        return (lat, lon);
    }
}
