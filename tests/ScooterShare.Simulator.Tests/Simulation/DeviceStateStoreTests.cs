using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ScooterShare.Simulator.Devices;
using ScooterShare.Simulator.Simulation;

namespace ScooterShare.Simulator.Tests.Simulation;

[Trait("Category", "Unit")]
public sealed class DeviceStateStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "scootershare-sim-" + Guid.NewGuid().ToString("N"));
    private readonly DeviceStateStore _store;

    public DeviceStateStoreTests()
    {
        var options = Options.Create(new SimulatorOptions { StateDirectory = _directory });
        _store = new DeviceStateStore(options, new FakeTimeProvider(Now), NullLogger<DeviceStateStore>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task BootAsync_WhenScooterIsNew_StartsAtEpochOneAndSavesTheState()
    {
        // Arrange
        var vehicleId = Guid.CreateVersion7();

        // Act
        var state = await _store.BootAsync(vehicleId, () => NewState(vehicleId), Ct);

        // Assert
        state.Epoch.ShouldBe(1);
        File.Exists(Path.Combine(_directory, $"{vehicleId:D}.json")).ShouldBeTrue();
    }

    [Fact]
    public async Task BootAsync_WhenScooterBootsAgain_IncrementsEpochAndKeepsItsPosition()
    {
        // Arrange: the scooter was parked somewhere else before the restart
        var vehicleId = Guid.CreateVersion7();
        var first = await _store.BootAsync(vehicleId, () => NewState(vehicleId), Ct);
        first.Lat = 41.0;
        await _store.SaveAsync(first, Ct);

        // Act
        var second = await _store.BootAsync(vehicleId, () => throw new InvalidOperationException("must load, not create"), Ct);

        // Assert: a restart never reuses an epoch, otherwise new messages would look old (§9.5)
        second.Epoch.ShouldBe(2);
        second.Lat.ShouldBe(41.0);
    }

    [Fact]
    public async Task BootAsync_WhenStateFileIsCorrupt_StartsAboveAnyEarlierEpoch()
    {
        // Arrange
        var vehicleId = Guid.CreateVersion7();
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, $"{vehicleId:D}.json"), "{ not json", Ct);

        // Act
        var state = await _store.BootAsync(vehicleId, () => NewState(vehicleId), Ct);

        // Assert: the last epoch is unknown, so the store jumps to wall-clock seconds, far above any boot count
        state.Epoch.ShouldBe(Now.ToUnixTimeSeconds() + 1);
    }

    private static DeviceState NewState(Guid vehicleId) => new() { VehicleId = vehicleId, Lat = 40.99, Lon = 29.03, BatteryPct = 80 };
}
