using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class VehicleTypeTests
{
    [Fact]
    public void Create_WhenInputIsValid_NormalizesCodeAndKeepsTheProperties()
    {
        // Act
        var result = VehicleType.Create("  Scooter_Standing ", VehicleFormFactor.ScooterStanding, VehiclePropulsion.Electric, maxRangeM: 30_000);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var type = result.Value;
        type.Code.ShouldBe("scooter_standing");
        type.FormFactor.ShouldBe(VehicleFormFactor.ScooterStanding);
        type.Propulsion.ShouldBe(VehiclePropulsion.Electric);
        type.MaxRangeM.ShouldBe(30_000);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("scooter standing")]
    [InlineData("scooter.standing")]
    public void Create_WhenCodeIsBlankOrHasInvalidCharacters_ReturnsInvalidVehicleTypeCode(string code)
    {
        // Act
        var result = VehicleType.Create(code, VehicleFormFactor.ScooterStanding, VehiclePropulsion.Electric, maxRangeM: 30_000);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidVehicleTypeCode);
    }

    [Fact]
    public void Create_WhenCodeIsLongerThanAllowed_ReturnsInvalidVehicleTypeCode()
    {
        // Arrange
        var tooLong = new string('a', VehicleType.MaxCodeLength + 1);

        // Act
        var result = VehicleType.Create(tooLong, VehicleFormFactor.ScooterStanding, VehiclePropulsion.Electric, maxRangeM: 30_000);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidVehicleTypeCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_WhenMaxRangeIsNotPositive_ReturnsInvalidMaxRange(int maxRangeM)
    {
        // Act
        var result = VehicleType.Create("scooter_standing", VehicleFormFactor.ScooterStanding, VehiclePropulsion.Electric, maxRangeM);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidMaxRange);
    }
}
