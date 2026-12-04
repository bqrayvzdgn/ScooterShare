using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Fleet.Contracts;

/// <summary>
/// A vehicle moved between MDS states. States and the event type are MDS snake_case strings
/// (<c>available</c>, <c>on_trip</c>, <c>trip_start</c>), so consumers need no Fleet types to read them.
/// Rentals builds its availability read model from it. The schema only ever grows (a change needs a V2).
/// </summary>
public sealed record VehicleStateChanged : IntegrationEvent
{
    public required Guid VehicleId { get; init; }

    public required string From { get; init; }

    public required string To { get; init; }

    /// <summary>The MDS <c>event_type</c> behind the change.</summary>
    public required string EventType { get; init; }

    /// <summary>When the change happened; equal to <see cref="IntegrationEvent.OccurredAt"/> today.</summary>
    public required DateTimeOffset At { get; init; }
}
