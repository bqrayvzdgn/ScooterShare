using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Telemetry.Contracts.Vehicles;

/// <summary>
/// A scooter's position as Telemetry accepted it (ARCHITECTURE.md §7.1). Throttled, never raw: on a trip at most once
/// every 5 seconds, while parked only after a real move (more than 25 m), and whenever the lock state changes.
/// </summary>
/// <remarks>
/// Fleet consumes it to keep <c>last_location</c> and the "nearby" map current. <see cref="BatteryPct"/> rides along
/// because Fleet stores position and charge together; a separate battery event with thresholds comes in M2.
/// </remarks>
public sealed record VehiclePositionChanged : IntegrationEvent
{
    public required Guid VehicleId { get; init; }

    public required GeoPoint Location { get; init; }

    public required double AccuracyM { get; init; }

    public required double SpeedKph { get; init; }

    public required int BatteryPct { get; init; }

    /// <summary>The device's own timestamp for this position (UTC).</summary>
    public required DateTimeOffset DeviceTs { get; init; }

    /// <summary>True while the scooter is unlocked (someone is riding it).</summary>
    public required bool IsOnTrip { get; init; }
}
