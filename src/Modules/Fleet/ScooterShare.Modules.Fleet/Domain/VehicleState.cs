namespace ScooterShare.Modules.Fleet.Domain;

/// <summary>
/// MDS 2.0 vehicle states (ARCHITECTURE.md §5). Stored and serialized as snake_case strings
/// (<c>non_operational</c>), the spelling MDS uses. <see cref="Unknown"/> is ours, not MDS's: the state of a
/// freshly registered vehicle before the device reports in. Transitions live in <see cref="VehicleStateMachine"/>.
/// </summary>
internal enum VehicleState
{
    Unknown,
    Available,
    Reserved,
    OnTrip,
    NonOperational,
    NonContactable,
    Removed,
}
