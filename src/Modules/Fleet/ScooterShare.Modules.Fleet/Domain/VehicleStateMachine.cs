using System.Collections.Frozen;

namespace ScooterShare.Modules.Fleet.Domain;

/// <summary>
/// The MDS transition table from ARCHITECTURE.md §5 as data: (current state, event) → next state. Keeping it in
/// one table means the diagram and the code can be compared line by line, and the tests can enumerate every
/// pair that is <em>not</em> in it.
/// </summary>
/// <remarks>
/// <see cref="VehicleEventType.CommsLost"/> and <see cref="VehicleEventType.CommsRestored"/> are not in the table:
/// their target depends on the vehicle (the state before the connection dropped), so <see cref="Vehicle"/>
/// handles them itself.
/// </remarks>
internal static class VehicleStateMachine
{
    public static readonly FrozenDictionary<(VehicleState From, VehicleEventType Event), VehicleState> Transitions =
        new Dictionary<(VehicleState, VehicleEventType), VehicleState>
        {
            [(VehicleState.Unknown, VehicleEventType.Located)] = VehicleState.Available,
            [(VehicleState.Unknown, VehicleEventType.ProviderDropOff)] = VehicleState.Available,
            [(VehicleState.Removed, VehicleEventType.ProviderDropOff)] = VehicleState.Available,

            [(VehicleState.Available, VehicleEventType.ReservationStart)] = VehicleState.Reserved,
            [(VehicleState.Reserved, VehicleEventType.ReservationCancel)] = VehicleState.Available,
            [(VehicleState.Reserved, VehicleEventType.TripStart)] = VehicleState.OnTrip,
            [(VehicleState.OnTrip, VehicleEventType.TripEnd)] = VehicleState.Available,

            [(VehicleState.Available, VehicleEventType.BatteryLow)] = VehicleState.NonOperational,
            [(VehicleState.Available, VehicleEventType.Maintenance)] = VehicleState.NonOperational,
            [(VehicleState.Available, VehicleEventType.OffHours)] = VehicleState.NonOperational,
            [(VehicleState.NonOperational, VehicleEventType.BatteryCharged)] = VehicleState.Available,
            [(VehicleState.NonOperational, VehicleEventType.OnHours)] = VehicleState.Available,

            [(VehicleState.Available, VehicleEventType.MaintenancePickUp)] = VehicleState.Removed,
            [(VehicleState.Available, VehicleEventType.RebalancePickUp)] = VehicleState.Removed,
            [(VehicleState.NonOperational, VehicleEventType.MaintenancePickUp)] = VehicleState.Removed,
        }.ToFrozenDictionary();

    /// <summary>States a connection loss moves into <c>non_contactable</c> (and back from it on restore).</summary>
    public static readonly FrozenSet<VehicleState> CommsLossStates =
        new[] { VehicleState.Available, VehicleState.Reserved, VehicleState.NonOperational }.ToFrozenSet();
}
