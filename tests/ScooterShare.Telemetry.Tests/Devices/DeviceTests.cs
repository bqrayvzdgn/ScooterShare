using ScooterShare.Telemetry.Devices;

namespace ScooterShare.Telemetry.Tests.Devices;

/// <summary>Ordering by <c>(epoch, seq)</c> (§9.5) and the <c>VehiclePositionChanged</c> throttle (§7.1).</summary>
[Trait("Category", "Unit")]
public sealed class DeviceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly PositionPublishPolicy Policy = new(TimeSpan.FromSeconds(5), ParkedMoveThresholdM: 25);

    /// <summary>About 11 m north per 0.0001 degree of latitude.</summary>
    private const double TenMetresLat = 0.00009;

    [Fact]
    public void RecordTelemetry_WhenFirstReport_PublishesPosition()
    {
        // Arrange
        var device = NewDevice();

        // Act
        var latest = device.RecordTelemetry(Reading(epoch: 1, seq: 1), Policy);

        // Assert
        latest.ShouldBeTrue();
        device.LastEpoch.ShouldBe(1);
        device.LastSeq.ShouldBe(1);
        device.DomainEvents.OfType<DevicePositionReported>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RecordTelemetry_WhenOlderSeqArrivesLate_IgnoresIt()
    {
        // Arrange
        var device = NewDevice();
        device.RecordTelemetry(Reading(epoch: 1, seq: 5), Policy);
        _ = device.DequeueDomainEvents();

        // Act: seq 4 overtaken by seq 5, even though its device clock looks later
        var latest = device.RecordTelemetry(Reading(epoch: 1, seq: 4, lat: 41.0, at: Now.AddMinutes(1)), Policy);

        // Assert
        latest.ShouldBeFalse();
        device.LastSeq.ShouldBe(5);
        device.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void RecordTelemetry_WhenDeviceRebooted_TreatsNewEpochAsNewerDespiteLowerSeq()
    {
        // Arrange
        var device = NewDevice();
        device.RecordTelemetry(Reading(epoch: 1, seq: 900), Policy);

        // Act: after a reboot the counter starts again, but the boot counter went up
        var latest = device.RecordTelemetry(Reading(epoch: 2, seq: 1), Policy);

        // Assert
        latest.ShouldBeTrue();
        device.LastEpoch.ShouldBe(2);
        device.LastSeq.ShouldBe(1);
    }

    [Theory]
    [InlineData(1, false)] // ~10 m: GPS jitter, not a move
    [InlineData(3, true)]  // ~30 m: a real move
    public void RecordTelemetry_WhenParked_PublishesOnlyAfterMovingPastTheThreshold(int tensOfMetres, bool expectPublish)
    {
        // Arrange
        var device = NewDevice();
        device.RecordTelemetry(Reading(epoch: 1, seq: 1), Policy);
        _ = device.DequeueDomainEvents();

        // Act
        device.RecordTelemetry(Reading(epoch: 1, seq: 2, lat: 40.99 + (tensOfMetres * TenMetresLat), at: Now.AddMinutes(1)), Policy);

        // Assert
        device.DomainEvents.OfType<DevicePositionReported>().Any().ShouldBe(expectPublish);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void RecordTelemetry_WhenOnTrip_PublishesAtMostEveryFiveSeconds(int secondsLater, bool expectPublish)
    {
        // Arrange
        var device = NewDevice();
        device.RecordTelemetry(Reading(epoch: 1, seq: 1, locked: false), Policy);
        _ = device.DequeueDomainEvents();

        // Act
        device.RecordTelemetry(Reading(epoch: 1, seq: 2, lat: 40.991, locked: false, at: Now.AddSeconds(secondsLater)), Policy);

        // Assert
        device.DomainEvents.OfType<DevicePositionReported>().Any().ShouldBe(expectPublish);
    }

    [Fact]
    public void RecordTelemetry_WhenLockStateChanges_PublishesAtOnce()
    {
        // Arrange: parked, then unlocked one second later without moving
        var device = NewDevice();
        device.RecordTelemetry(Reading(epoch: 1, seq: 1), Policy);
        _ = device.DequeueDomainEvents();

        // Act
        device.RecordTelemetry(Reading(epoch: 1, seq: 2, locked: false, at: Now.AddSeconds(1)), Policy);

        // Assert
        device.DomainEvents.OfType<DevicePositionReported>().ShouldHaveSingleItem().Reading.Locked.ShouldBeFalse();
    }

    private static Device NewDevice() => Device.Provisioned(Guid.CreateVersion7(), Now, Now);

    private static TelemetryReading Reading(long epoch, long seq, double lat = 40.99, bool locked = true, DateTimeOffset? at = null) =>
        new(epoch, seq, at ?? Now, lat, 29.03, AccuracyM: 5, SpeedKph: locked ? 0 : 15, BatteryPct: 80, locked);
}
