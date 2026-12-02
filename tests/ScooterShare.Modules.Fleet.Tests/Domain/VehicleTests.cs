using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class VehicleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly VehicleTypeId TypeId = VehicleTypeId.New();

    [Fact]
    public void Register_WhenInputIsValid_NormalizesCodeAndStartsInUnknownState()
    {
        // Act
        var result = Vehicle.Register("  kdk-0001 ", TypeId, Now);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var vehicle = result.Value;
        vehicle.Code.ShouldBe("KDK-0001");
        vehicle.VehicleTypeId.ShouldBe(TypeId);
        vehicle.State.ShouldBe(VehicleState.Unknown);
        vehicle.RegisteredAt.ShouldBe(Now);
    }

    [Fact]
    public void Register_WhenInputIsValid_RaisesVehicleRegistered()
    {
        // Act
        var vehicle = Vehicle.Register("KDK-0001", TypeId, Now).Value;

        // Assert
        var raised = vehicle.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<VehicleRegisteredDomainEvent>();
        raised.VehicleId.ShouldBe(vehicle.Id);
        raised.VehicleTypeId.ShouldBe(TypeId);
        raised.OccurredAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("KDK 0001")]
    [InlineData("KDK_0001")]
    [InlineData("KDK-000Ü")]
    public void Register_WhenCodeIsBlankOrHasInvalidCharacters_ReturnsInvalidVehicleCode(string code)
    {
        // Act
        var result = Vehicle.Register(code, TypeId, Now);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidVehicleCode);
    }

    [Fact]
    public void Register_WhenCodeIsLongerThanAllowed_ReturnsInvalidVehicleCode()
    {
        // Arrange
        var tooLong = new string('A', Vehicle.MaxCodeLength + 1);

        // Act
        var result = Vehicle.Register(tooLong, TypeId, Now);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidVehicleCode);
    }

    [Fact]
    public void Register_WhenVehicleTypeIdIsEmpty_ReturnsInvalidVehicleType()
    {
        // Act
        var result = Vehicle.Register("KDK-0001", default, Now);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidVehicleType);
    }
}
