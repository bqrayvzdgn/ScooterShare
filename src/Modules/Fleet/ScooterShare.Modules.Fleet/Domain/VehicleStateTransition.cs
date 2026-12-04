using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Fleet.Contracts;

namespace ScooterShare.Modules.Fleet.Domain;

/// <summary>
/// One row of <c>vehicle_state_history</c>: an append-only audit of every MDS transition, the data an MDS
/// <c>/events</c> feed is built from. Created only by <see cref="Vehicle"/>; never updated.
/// </summary>
internal sealed class VehicleStateTransition : Entity<Guid>
{
    /// <summary>Also the width of the database column.</summary>
    public const int MaxSourceLength = 64;

    public VehicleStateTransition(
        VehicleId vehicleId,
        VehicleState fromState,
        VehicleState toState,
        VehicleEventType eventType,
        DateTimeOffset occurredAt,
        string source,
        Guid? correlationId)
        : base(Guid.CreateVersion7())
    {
        VehicleId = vehicleId;
        FromState = fromState;
        ToState = toState;
        EventType = eventType;
        OccurredAt = occurredAt;
        Source = source;
        CorrelationId = correlationId;
    }

    public VehicleId VehicleId { get; private set; }

    public VehicleState FromState { get; private set; }

    public VehicleState ToState { get; private set; }

    public VehicleEventType EventType { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Who asked for the change, e.g. <c>rentals</c> or <c>telemetry</c>.</summary>
    public string Source { get; private set; }

    /// <summary>The ID that ties the change to its cause, e.g. the rental or the integration event.</summary>
    public Guid? CorrelationId { get; private set; }
}
