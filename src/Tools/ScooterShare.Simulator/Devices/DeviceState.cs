namespace ScooterShare.Simulator.Devices;

/// <summary>
/// What a scooter remembers across restarts (its "flash memory"): the boot counter and where it was last parked.
/// </summary>
/// <remarks>Public because integration tests drive <see cref="ScooterDevice"/> directly (ARCHITECTURE.md §16).</remarks>
public sealed class DeviceState
{
    public required Guid VehicleId { get; init; }

    /// <summary>Boot counter. <see cref="Simulation.DeviceStateStore"/> adds one at every start, as real firmware would.</summary>
    public long Epoch { get; set; }

    public double Lat { get; set; }

    public double Lon { get; set; }

    public int BatteryPct { get; set; }
}
