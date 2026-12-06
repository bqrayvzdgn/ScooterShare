using ScooterShare.Simulator.Simulation;

namespace ScooterShare.Simulator.Tests.Simulation;

[Trait("Category", "Unit")]
public sealed class StartingPositionsTests
{
    private const double CenterLat = 40.9903;
    private const double CenterLon = 29.0290;
    private const double SpreadM = 1500;

    [Fact]
    public void RandomPointInDisc_ForManySamples_StaysWithinTheSpread()
    {
        // Arrange: a fixed seed keeps the test repeatable
        var random = new Random(42);

        // Act
        var points = Enumerable.Range(0, 1000)
            .Select(_ => StartingPositions.RandomPointInDisc(CenterLat, CenterLon, SpreadM, random))
            .ToList();

        // Assert: within the radius (plus a little for the flat-earth approximation), and not all in one spot
        points.ShouldAllBe(p => DistanceM(p.Lat, p.Lon) <= SpreadM * 1.01);
        points.Count(p => DistanceM(p.Lat, p.Lon) > SpreadM / 2).ShouldBeGreaterThan(500);
    }

    /// <summary>Great-circle (haversine) distance from the centre, independent of the code under test.</summary>
    private static double DistanceM(double lat, double lon)
    {
        const double EarthRadiusM = 6_371_000;
        var dLat = double.DegreesToRadians(lat - CenterLat);
        var dLon = double.DegreesToRadians(lon - CenterLon);
        var a = (Math.Sin(dLat / 2) * Math.Sin(dLat / 2))
            + (Math.Cos(double.DegreesToRadians(CenterLat)) * Math.Cos(double.DegreesToRadians(lat)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2));
        return 2 * EarthRadiusM * Math.Asin(Math.Sqrt(a));
    }
}
