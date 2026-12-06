namespace ScooterShare.Modules.Zones.Domain;

/// <summary>
/// One GBFS <c>geofencing_zones</c> rule (ARCHITECTURE.md §6): what a vehicle may do inside an area.
/// </summary>
/// <remarks>
/// The same shape is used inside a zone (<see cref="Zone.Rules"/>) and in <see cref="GlobalRule"/> (everywhere no
/// zone covers). Order matters in both lists: when several rules fit a vehicle type, the earlier one wins (GBFS).
/// </remarks>
internal sealed record GeofencingRule(
    IReadOnlyList<Guid> VehicleTypeIds,
    bool RideStartAllowed,
    bool RideEndAllowed,
    bool RideThroughAllowed,
    int? MaximumSpeedKph,
    bool StationParking)
{
    /// <summary>GBFS: a rule without <c>vehicle_type_ids</c> applies to every vehicle type.</summary>
    public bool AppliesToAllTypes => VehicleTypeIds.Count == 0;

    public bool AppliesTo(Guid vehicleTypeId) => AppliesToAllTypes || VehicleTypeIds.Contains(vehicleTypeId);
}
