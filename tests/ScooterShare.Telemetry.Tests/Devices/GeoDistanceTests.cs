using ScooterShare.Telemetry.Devices;

namespace ScooterShare.Telemetry.Tests.Devices;

[Trait("Category", "Unit")]
public sealed class GeoDistanceTests
{
    [Fact]
    public void Metres_ForOneDegreeOfLatitude_IsAbout111Kilometres()
    {
        // Act
        var metres = GeoDistance.Metres(40, 29, 41, 29);

        // Assert: 2πR / 360 with R = 6371 km
        metres.ShouldBe(111_195, tolerance: 1);
    }

    [Fact]
    public void Metres_ForTheSamePoint_IsZero() =>
        GeoDistance.Metres(40.9903, 29.0290, 40.9903, 29.0290).ShouldBe(0);
}
