using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.BuildingBlocks.Tests.Contracts;

[Trait("Category", "Unit")]
public sealed class GeoPointTests
{
    [Fact]
    public void Constructor_ValidCoordinates_KeepsLatAndLon()
    {
        // Act
        var kadikoy = new GeoPoint(40.9903, 29.0290);

        // Assert
        kadikoy.Lat.ShouldBe(40.9903);
        kadikoy.Lon.ShouldBe(29.0290);
    }

    [Theory]
    [InlineData(91, 0)]
    [InlineData(-91, 0)]
    [InlineData(0, 181)]
    [InlineData(0, -181)]
    [InlineData(double.NaN, 0)]
    public void Constructor_OutOfRange_Throws(double lat, double lon)
    {
        // Act / Assert
        Should.Throw<ArgumentOutOfRangeException>(() => new GeoPoint(lat, lon));
        GeoPoint.IsValid(lat, lon).ShouldBeFalse();
    }
}
