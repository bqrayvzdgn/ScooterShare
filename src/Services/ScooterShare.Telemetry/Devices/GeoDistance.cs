namespace ScooterShare.Telemetry.Devices;

/// <summary>Distance between two GPS points, without a database round trip.</summary>
internal static class GeoDistance
{
    private const double EarthRadiusM = 6_371_000;

    /// <summary>
    /// Great-circle distance (haversine formula) in metres. Accurate to well under a metre at scooter distances, which
    /// is plenty for a 25 m threshold.
    /// </summary>
    public static double Metres(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = double.DegreesToRadians(lat2 - lat1);
        var dLon = double.DegreesToRadians(lon2 - lon1);
        var a = (Math.Sin(dLat / 2) * Math.Sin(dLat / 2))
            + (Math.Cos(double.DegreesToRadians(lat1)) * Math.Cos(double.DegreesToRadians(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2));
        return 2 * EarthRadiusM * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
