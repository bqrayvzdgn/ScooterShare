using System.Globalization;

namespace ScooterShare.BuildingBlocks.Contracts;

/// <summary>
/// WGS84 coordinate used everywhere outside Infrastructure.
/// Infrastructure converts it to a NetTopologySuite <c>Point</c> — careful: there <c>X = Lon</c>, <c>Y = Lat</c>, SRID 4326.
/// </summary>
public readonly record struct GeoPoint
{
    public GeoPoint(double lat, double lon)
    {
        if (double.IsNaN(lat) || lat is < -90 or > 90)
        {
            throw new ArgumentOutOfRangeException(nameof(lat), lat, "Latitude must be between -90 and 90.");
        }

        if (double.IsNaN(lon) || lon is < -180 or > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(lon), lon, "Longitude must be between -180 and 180.");
        }

        Lat = lat;
        Lon = lon;
    }

    public double Lat { get; init; }

    public double Lon { get; init; }

    public static bool IsValid(double lat, double lon) =>
        !double.IsNaN(lat) && !double.IsNaN(lon) && lat is >= -90 and <= 90 && lon is >= -180 and <= 180;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"({Lat}, {Lon})");
}
