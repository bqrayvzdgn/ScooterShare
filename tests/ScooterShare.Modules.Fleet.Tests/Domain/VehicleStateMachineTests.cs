using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Tests.Domain;

/// <summary>
/// Step 1.3 "done" criterion: every transition of ARCHITECTURE.md §5 works, and every other (state, event) pair
/// is refused. The refused pairs are generated from the full cross product, so a pair added to the enum but
/// forgotten in the table is caught here.
/// </summary>
[Trait("Category", "Unit")]
public sealed class VehicleStateMachineTests
{
    // Theory arguments are enum names: xUnit test methods are public, the Fleet enums are internal.
    private const string Source = "test";
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    public static TheoryData<string, string, string> ValidTransitions()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var ((from, eventType), to) in VehicleStateMachine.Transitions)
        {
            data.Add(from.ToString(), eventType.ToString(), to.ToString());
        }

        return data;
    }

    public static TheoryData<string, string> InvalidTransitions()
    {
        var data = new TheoryData<string, string>();
        foreach (var state in Enum.GetValues<VehicleState>())
        {
            foreach (var eventType in Enum.GetValues<VehicleEventType>())
            {
                if (!IsAllowed(state, eventType))
                {
                    data.Add(state.ToString(), eventType.ToString());
                }
            }
        }

        return data;

        static bool IsAllowed(VehicleState state, VehicleEventType eventType) => eventType switch
        {
            VehicleEventType.CommsLost => VehicleStateMachine.CommsLossStates.Contains(state) || state == VehicleState.OnTrip,
            VehicleEventType.CommsRestored => state == VehicleState.NonContactable,
            _ => VehicleStateMachine.Transitions.ContainsKey((state, eventType)),
        };
    }

    [Theory]
    [MemberData(nameof(ValidTransitions))]
    public void Apply_WhenTransitionIsInStateMachine_MovesToNextStateAndRecordsIt(string fromName, string eventName, string toName)
    {
        // Arrange
        var from = Enum.Parse<VehicleState>(fromName);
        var eventType = Enum.Parse<VehicleEventType>(eventName);
        var to = Enum.Parse<VehicleState>(toName);
        var vehicle = VehicleIn(from);
        var correlationId = Guid.CreateVersion7();

        // Act
        var result = vehicle.Apply(eventType, Now, Source, correlationId);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        vehicle.State.ShouldBe(to);
        vehicle.LastEventType.ShouldBe(eventType);

        var row = vehicle.StateHistory.Last();
        row.VehicleId.ShouldBe(vehicle.Id);
        row.FromState.ShouldBe(from);
        row.ToState.ShouldBe(to);
        row.EventType.ShouldBe(eventType);
        row.OccurredAt.ShouldBe(Now);
        row.Source.ShouldBe(Source);
        row.CorrelationId.ShouldBe(correlationId);

        var raised = vehicle.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<VehicleStateChangedDomainEvent>();
        raised.ShouldBe(new VehicleStateChangedDomainEvent(vehicle.Id, from, to, eventType, Now));
    }

    [Theory]
    [MemberData(nameof(InvalidTransitions))]
    public void Apply_WhenTransitionIsNotInStateMachine_ReturnsInvalidStateTransitionAndChangesNothing(string fromName, string eventName)
    {
        // Arrange
        var from = Enum.Parse<VehicleState>(fromName);
        var eventType = Enum.Parse<VehicleEventType>(eventName);
        var vehicle = VehicleIn(from);
        var historyCount = vehicle.StateHistory.Count;
        var lastEventType = vehicle.LastEventType;
        var isContactable = vehicle.IsContactable;

        // Act
        var result = vehicle.Apply(eventType, Now, Source);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidStateTransition);
        vehicle.State.ShouldBe(from);
        vehicle.LastEventType.ShouldBe(lastEventType);
        vehicle.IsContactable.ShouldBe(isContactable);
        vehicle.StateHistory.Count.ShouldBe(historyCount);
        vehicle.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(nameof(VehicleState.Available))]
    [InlineData(nameof(VehicleState.Reserved))]
    [InlineData(nameof(VehicleState.NonOperational))]
    public void Apply_WhenCommsLostThenRestored_ReturnsToStateBeforeCommsLost(string beforeName)
    {
        // Arrange
        var before = Enum.Parse<VehicleState>(beforeName);
        var vehicle = VehicleIn(before);

        // Act
        var lost = vehicle.Apply(VehicleEventType.CommsLost, Now, Source);
        var stateWhileLost = vehicle.State;
        var contactableWhileLost = vehicle.IsContactable;
        var restored = vehicle.Apply(VehicleEventType.CommsRestored, Now.AddMinutes(5), Source);

        // Assert
        lost.IsSuccess.ShouldBeTrue();
        stateWhileLost.ShouldBe(VehicleState.NonContactable);
        contactableWhileLost.ShouldBeFalse();

        restored.IsSuccess.ShouldBeTrue();
        vehicle.State.ShouldBe(before);
        vehicle.IsContactable.ShouldBeTrue();
        vehicle.StateBeforeCommsLost.ShouldBeNull();
        vehicle.LastSeenAt.ShouldBe(Now.AddMinutes(5));
        vehicle.LastEventType.ShouldBe(VehicleEventType.CommsRestored);
        vehicle.DomainEvents.OfType<VehicleStateChangedDomainEvent>().Select(e => e.To)
            .ShouldBe([VehicleState.NonContactable, before]);
    }

    [Fact]
    public void Apply_WhenCommsLostOnTrip_StaysOnTripAndOnlyMarksNotContactable()
    {
        // Arrange
        var vehicle = VehicleIn(VehicleState.OnTrip);
        var historyCount = vehicle.StateHistory.Count;

        // Act
        var result = vehicle.Apply(VehicleEventType.CommsLost, Now, Source);

        // Assert: the rider is still riding, so neither the state nor the history changes.
        result.IsSuccess.ShouldBeTrue();
        vehicle.State.ShouldBe(VehicleState.OnTrip);
        vehicle.IsContactable.ShouldBeFalse();
        vehicle.StateBeforeCommsLost.ShouldBeNull();
        vehicle.StateHistory.Count.ShouldBe(historyCount);
        vehicle.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Apply_WhenCommsRestoredOnTrip_MarksContactableAgain()
    {
        // Arrange
        var vehicle = VehicleIn(VehicleState.OnTrip);
        vehicle.Apply(VehicleEventType.CommsLost, Now, Source).IsSuccess.ShouldBeTrue();

        // Act
        var result = vehicle.Apply(VehicleEventType.CommsRestored, Now.AddMinutes(1), Source);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        vehicle.State.ShouldBe(VehicleState.OnTrip);
        vehicle.IsContactable.ShouldBeTrue();
        vehicle.LastSeenAt.ShouldBe(Now.AddMinutes(1));
        vehicle.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Apply_WhenCommsLostTwiceOnTrip_ReturnsInvalidStateTransition()
    {
        // Arrange
        var vehicle = VehicleIn(VehicleState.OnTrip);
        vehicle.Apply(VehicleEventType.CommsLost, Now, Source).IsSuccess.ShouldBeTrue();

        // Act
        var result = vehicle.Apply(VehicleEventType.CommsLost, Now, Source);

        // Assert
        result.Error.ShouldBe(FleetErrors.InvalidStateTransition);
        vehicle.IsContactable.ShouldBeFalse();
    }

    [Fact]
    public void Apply_WhenTripEndsAfterCommsLostOnTrip_EndsTripAndKeepsNotContactable()
    {
        // Arrange: offline end of trip (ARCHITECTURE.md §9.4): Rentals may end the trip while the device is silent.
        var vehicle = VehicleIn(VehicleState.OnTrip);
        vehicle.Apply(VehicleEventType.CommsLost, Now, Source).IsSuccess.ShouldBeTrue();

        // Act
        var result = vehicle.Apply(VehicleEventType.TripEnd, Now.AddMinutes(1), Source);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        vehicle.State.ShouldBe(VehicleState.Available);
        vehicle.IsContactable.ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Apply_WhenSourceIsBlank_Throws(string source)
    {
        // Arrange
        var vehicle = VehicleIn(VehicleState.Unknown);

        // Act + Assert: a caller without a source is a programming error, not a business rule.
        Should.Throw<ArgumentException>(() => vehicle.Apply(VehicleEventType.Located, Now, source));
    }

    /// <summary>Drives a fresh vehicle into <paramref name="state"/> through valid events, then clears its events.</summary>
    private static Vehicle VehicleIn(VehicleState state)
    {
        var vehicle = Vehicle.Register("KDK-0001", VehicleTypeId.New(), Now.AddHours(-1)).Value;
        VehicleEventType[] path = state switch
        {
            VehicleState.Unknown => [],
            VehicleState.Available => [VehicleEventType.Located],
            VehicleState.Reserved => [VehicleEventType.Located, VehicleEventType.ReservationStart],
            VehicleState.OnTrip => [VehicleEventType.Located, VehicleEventType.ReservationStart, VehicleEventType.TripStart],
            VehicleState.NonOperational => [VehicleEventType.Located, VehicleEventType.BatteryLow],
            VehicleState.Removed => [VehicleEventType.Located, VehicleEventType.MaintenancePickUp],
            VehicleState.NonContactable => [VehicleEventType.Located, VehicleEventType.CommsLost],
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };

        foreach (var eventType in path)
        {
            vehicle.Apply(eventType, Now.AddMinutes(-30), Source).IsSuccess.ShouldBeTrue();
        }

        vehicle.State.ShouldBe(state);
        vehicle.DequeueDomainEvents();
        return vehicle;
    }
}
