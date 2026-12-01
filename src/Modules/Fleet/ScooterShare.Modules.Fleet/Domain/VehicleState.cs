namespace ScooterShare.Modules.Fleet.Domain;

/// <summary>
/// MDS 2.0 vehicle states (ARCHITECTURE.md §5). Stored and serialized as snake_case strings
/// (<c>non_operational</c>), the spelling MDS uses. Step 1.2 only creates vehicles in <see cref="Unknown"/>;
/// the transitions between states arrive with the state machine in step 1.3.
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
