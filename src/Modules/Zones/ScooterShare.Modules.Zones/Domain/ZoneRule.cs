namespace ScooterShare.Modules.Zones.Domain;

/// <summary>A row of <c>zones.zone_rules</c>: a <see cref="GeofencingRule"/> at its place in the zone's list.</summary>
internal sealed class ZoneRule
{
    private ZoneRule()
    {
        VehicleTypeIds = [];
    }

    public ZoneRule(int position, GeofencingRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        Position = position;
        VehicleTypeIds = [.. rule.VehicleTypeIds];
        RideStartAllowed = rule.RideStartAllowed;
        RideEndAllowed = rule.RideEndAllowed;
        RideThroughAllowed = rule.RideThroughAllowed;
        MaximumSpeedKph = rule.MaximumSpeedKph;
        StationParking = rule.StationParking;
    }

    /// <summary>0-based place in the GBFS <c>rules</c> array; a smaller position wins.</summary>
    public int Position { get; private set; }

    public List<Guid> VehicleTypeIds { get; private set; }

    public bool RideStartAllowed { get; private set; }

    public bool RideEndAllowed { get; private set; }

    public bool RideThroughAllowed { get; private set; }

    public int? MaximumSpeedKph { get; private set; }

    public bool StationParking { get; private set; }

    public GeofencingRule ToRule() =>
        new(VehicleTypeIds, RideStartAllowed, RideEndAllowed, RideThroughAllowed, MaximumSpeedKph, StationParking);
}
