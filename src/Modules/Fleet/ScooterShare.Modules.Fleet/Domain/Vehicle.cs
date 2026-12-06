using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Fleet.Contracts;

namespace ScooterShare.Modules.Fleet.Domain;

internal sealed record VehicleRegisteredDomainEvent(VehicleId VehicleId, VehicleTypeId VehicleTypeId, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record VehicleStateChangedDomainEvent(
    VehicleId VehicleId,
    VehicleState From,
    VehicleState To,
    VehicleEventType EventType,
    DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// A scooter in the fleet. <see cref="Code"/> is the human-readable label printed on the vehicle (<c>KDK-0001</c>);
/// <see cref="Entity{TId}.Id"/> is what other modules store.
/// </summary>
internal sealed class Vehicle : AggregateRoot<VehicleId>
{
    /// <summary>Also the width of the database column.</summary>
    public const int MaxCodeLength = 16;

    // Only new rows are ever added; EF inserts them on save. The history is never loaded with the vehicle.
    private readonly List<VehicleStateTransition> _stateHistory = [];

    private Vehicle(VehicleId id, string code, VehicleTypeId vehicleTypeId, VehicleState state, DateTimeOffset registeredAt)
        : base(id)
    {
        Code = code;
        VehicleTypeId = vehicleTypeId;
        State = state;
        RegisteredAt = registeredAt;
    }

    public string Code { get; private set; }

    public VehicleTypeId VehicleTypeId { get; private set; }

    public VehicleState State { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>The MDS event behind the current <see cref="State"/>; <c>null</c> until the first transition.</summary>
    public VehicleEventType? LastEventType { get; private set; }

    /// <summary>Where a <see cref="VehicleEventType.CommsRestored"/> returns to; set only while <c>non_contactable</c>.</summary>
    public VehicleState? StateBeforeCommsLost { get; private set; }

    /// <summary>
    /// Tracked apart from <see cref="State"/> because a vehicle on a trip stays <c>on_trip</c> when its connection
    /// drops (ARCHITECTURE.md §5): the trip goes on, only this flag turns <c>false</c>.
    /// </summary>
    public bool IsContactable { get; private set; } = true;

    public DateTimeOffset? LastSeenAt { get; private set; }

    /// <summary>Where the device last said it was; <c>null</c> until its first report.</summary>
    public GeoPoint? LastLocation { get; private set; }

    /// <summary>0-100; <c>null</c> until the first report.</summary>
    public int? BatteryPct { get; private set; }

    /// <summary>Only the transitions made since the vehicle was loaded; the full history stays in the database.</summary>
    public IReadOnlyCollection<VehicleStateTransition> StateHistory => _stateHistory.AsReadOnly();

    /// <summary>Codes are compared case-insensitively, so they are stored in one canonical form.</summary>
    public static string NormalizeCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToUpperInvariant();
    }

    /// <summary>A new vehicle starts in MDS <c>unknown</c>: nothing is known until the device reports in.</summary>
    public static Result<Vehicle> Register(string code, VehicleTypeId vehicleTypeId, DateTimeOffset now)
    {
        var normalizedCode = NormalizeCode(code ?? string.Empty);
        if (!IsValidCode(normalizedCode))
        {
            return FleetErrors.InvalidVehicleCode;
        }

        if (vehicleTypeId.Value == Guid.Empty)
        {
            return FleetErrors.InvalidVehicleType;
        }

        var vehicle = new Vehicle(VehicleId.New(), normalizedCode, vehicleTypeId, VehicleState.Unknown, now);
        vehicle.Raise(new VehicleRegisteredDomainEvent(vehicle.Id, vehicleTypeId, now));
        return vehicle;
    }

    /// <summary>
    /// Applies an MDS event. A pair that is not in the §5 state machine is refused with
    /// <see cref="FleetErrors.InvalidStateTransition"/> and changes nothing.
    /// </summary>
    /// <param name="source">Who asked for the change (<c>rentals</c>, <c>telemetry</c> ...), kept in the history.</param>
    /// <param name="correlationId">The ID tying the change to its cause, e.g. the rental.</param>
    public Result Apply(VehicleEventType eventType, DateTimeOffset at, string source, Guid? correlationId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (source.Length > VehicleStateTransition.MaxSourceLength)
        {
            throw new ArgumentException($"The source may be at most {VehicleStateTransition.MaxSourceLength} characters.", nameof(source));
        }

        return eventType switch
        {
            VehicleEventType.CommsLost => LoseComms(at, source, correlationId),
            VehicleEventType.CommsRestored => RestoreComms(at, source, correlationId),
            _ when VehicleStateMachine.Transitions.TryGetValue((State, eventType), out var next) =>
                TransitionTo(next, eventType, at, source, correlationId),
            _ => FleetErrors.InvalidStateTransition,
        };
    }

    /// <summary>
    /// Records a position report from the device. The first report of a new vehicle is the MDS <c>located</c>
    /// event (<c>unknown → available</c>); later reports only move the vehicle and never change its state.
    /// Telemetry's throttled <c>VehiclePositionChanged</c> (2.3) and the dev seed call this.
    /// </summary>
    /// <remarks>
    /// A report older than the last one is ignored: events can arrive out of order (Outbox retries, redelivery), and
    /// an old position must not overwrite a newer one.
    /// </remarks>
    public Result ReportLocation(GeoPoint location, int batteryPct, DateTimeOffset at, string source)
    {
        if (batteryPct is < 0 or > 100)
        {
            return FleetErrors.InvalidBatteryLevel;
        }

        if (LastSeenAt is { } lastSeen && at < lastSeen)
        {
            return Result.Success();
        }

        LastLocation = location;
        BatteryPct = batteryPct;
        LastSeenAt = at;

        return State == VehicleState.Unknown
            ? Apply(VehicleEventType.Located, at, source)
            : Result.Success();
    }

    private Result LoseComms(DateTimeOffset at, string source, Guid? correlationId)
    {
        // MDS does not end a trip when the connection drops, and neither do we: the rider is still riding.
        if (State == VehicleState.OnTrip && IsContactable)
        {
            IsContactable = false;
            return Result.Success();
        }

        if (!VehicleStateMachine.CommsLossStates.Contains(State))
        {
            return FleetErrors.InvalidStateTransition;
        }

        StateBeforeCommsLost = State;
        IsContactable = false;
        return TransitionTo(VehicleState.NonContactable, VehicleEventType.CommsLost, at, source, correlationId);
    }

    private Result RestoreComms(DateTimeOffset at, string source, Guid? correlationId)
    {
        if (State == VehicleState.OnTrip && !IsContactable)
        {
            IsContactable = true;
            LastSeenAt = at;
            return Result.Success();
        }

        if (State != VehicleState.NonContactable || StateBeforeCommsLost is not { } previous)
        {
            return FleetErrors.InvalidStateTransition;
        }

        StateBeforeCommsLost = null;
        IsContactable = true;
        LastSeenAt = at;
        return TransitionTo(previous, VehicleEventType.CommsRestored, at, source, correlationId);
    }

    private Result TransitionTo(VehicleState next, VehicleEventType eventType, DateTimeOffset at, string source, Guid? correlationId)
    {
        var previous = State;
        State = next;
        LastEventType = eventType;
        _stateHistory.Add(new VehicleStateTransition(Id, previous, next, eventType, at, source, correlationId));
        Raise(new VehicleStateChangedDomainEvent(Id, previous, next, eventType, at));
        return Result.Success();
    }

    private static bool IsValidCode(string code) =>
        code.Length is > 0 and <= MaxCodeLength
        && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-');
}
