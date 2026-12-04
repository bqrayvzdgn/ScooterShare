namespace ScooterShare.Modules.Fleet.Domain;

/// <summary>
/// The MDS 2.0 <c>event_type</c> that caused a state change: the "why" next to the "what" in
/// <c>vehicle_state_history</c>. Only the subset ARCHITECTURE.md §5 uses; stored as snake_case strings
/// (<c>trip_start</c>) like the MDS spec spells them.
/// </summary>
internal enum VehicleEventType
{
    Located,
    ProviderDropOff,
    ReservationStart,
    ReservationCancel,
    TripStart,
    TripEnd,
    BatteryLow,
    Maintenance,
    OffHours,
    BatteryCharged,
    OnHours,
    MaintenancePickUp,
    RebalancePickUp,
    CommsLost,
    CommsRestored,
}
