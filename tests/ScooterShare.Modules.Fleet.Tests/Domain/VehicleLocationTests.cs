using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class VehicleLocationTests
{
    private const string Source = "unit-test";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly GeoPoint Kadikoy = new(40.9903, 29.0290);

    [Fact]
    public void ReportLocation_WhenUnknown_StoresLocationAndBecomesAvailable()
    {
        // Arrange
        var vehicle = NewVehicle();

        // Act
        var result = vehicle.ReportLocation(Kadikoy, batteryPct: 87, Now, Source);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        vehicle.LastLocation.ShouldBe(Kadikoy);
        vehicle.BatteryPct.ShouldBe(87);
        vehicle.LastSeenAt.ShouldBe(Now);
        vehicle.State.ShouldBe(VehicleState.Available);
        vehicle.LastEventType.ShouldBe(VehicleEventType.Located);
        vehicle.DomainEvents.OfType<VehicleStateChangedDomainEvent>().ShouldHaveSingleItem().To.ShouldBe(VehicleState.Available);
    }

    [Fact]
    public void ReportLocation_WhenOnTrip_UpdatesLocationButKeepsState()
    {
        // Arrange
        var vehicle = NewVehicle();
        vehicle.ReportLocation(Kadikoy, 90, Now, Source);
        vehicle.Apply(VehicleEventType.ReservationStart, Now, Source);
        vehicle.Apply(VehicleEventType.TripStart, Now, Source);
        _ = vehicle.DequeueDomainEvents();
        var moved = new GeoPoint(40.9950, 29.0300);

        // Act
        var result = vehicle.ReportLocation(moved, 85, Now.AddMinutes(1), Source);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        vehicle.State.ShouldBe(VehicleState.OnTrip);
        vehicle.LastLocation.ShouldBe(moved);
        vehicle.LastSeenAt.ShouldBe(Now.AddMinutes(1));
        vehicle.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void ReportLocation_WhenReportIsOlderThanTheLastOne_KeepsTheNewerPosition()
    {
        // Arrange: events may arrive out of order (redelivery, Outbox retry)
        var vehicle = NewVehicle();
        var newer = new GeoPoint(40.9950, 29.0300);
        vehicle.ReportLocation(newer, 80, Now.AddMinutes(1), Source);

        // Act
        var result = vehicle.ReportLocation(Kadikoy, 90, Now, Source);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        vehicle.LastLocation.ShouldBe(newer);
        vehicle.BatteryPct.ShouldBe(80);
        vehicle.LastSeenAt.ShouldBe(Now.AddMinutes(1));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void ReportLocation_WhenBatteryOutOfRange_ReturnsInvalidBatteryLevelAndChangesNothing(int batteryPct)
    {
        // Arrange
        var vehicle = NewVehicle();

        // Act
        var result = vehicle.ReportLocation(Kadikoy, batteryPct, Now, Source);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidBatteryLevel);
        vehicle.LastLocation.ShouldBeNull();
        vehicle.BatteryPct.ShouldBeNull();
        vehicle.State.ShouldBe(VehicleState.Unknown);
    }

    [Fact]
    public void ReportLocation_WhenRemoved_StaysRemoved()
    {
        // Arrange: only an operator drop-off brings a removed vehicle back, not a location report.
        var vehicle = NewVehicle();
        vehicle.ReportLocation(Kadikoy, 90, Now, Source);
        vehicle.Apply(VehicleEventType.RebalancePickUp, Now, Source);

        // Act
        var result = vehicle.ReportLocation(Kadikoy, 90, Now.AddMinutes(1), Source);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        vehicle.State.ShouldBe(VehicleState.Removed);
    }

    private static Vehicle NewVehicle()
    {
        var vehicle = Vehicle.Register("KDK-0001", VehicleTypeId.New(), Now).Value;
        _ = vehicle.DequeueDomainEvents();
        return vehicle;
    }
}
