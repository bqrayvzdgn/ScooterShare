using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Seeding;

namespace ScooterShare.Modules.Fleet.Tests.Seeding;

[Trait("Category", "Unit")]
public sealed class SeedLayoutTests
{
    private static readonly GeoPoint Center = new(40.9903, 29.0290);

    [Fact]
    public void Spread_WhenCalledTwice_ReturnsTheSamePoint()
    {
        // Act
        var first = SeedLayout.Spread(Center, 1_500, number: 7, count: 20);
        var second = SeedLayout.Spread(Center, 1_500, number: 7, count: 20);

        // Assert: restarts and parallel instances must produce the same map.
        second.ShouldBe(first);
    }

    [Fact]
    public void Spread_ForEveryVehicle_StaysInsideTheAreaAndNeverRepeats()
    {
        // Act
        var points = Enumerable.Range(1, 20).Select(n => SeedLayout.Spread(Center, 1_500, n, 20)).ToList();

        // Assert
        points.Distinct().Count().ShouldBe(20);
        points.ShouldAllBe(p => Math.Abs(p.Lat - Center.Lat) * 111_320 <= 1_500);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(9999)]
    public void Battery_ForAnyVehicle_IsBetween40And100(int number)
    {
        // Act
        var battery = SeedLayout.Battery(number);

        // Assert
        battery.ShouldBeInRange(40, 100);
    }
}
