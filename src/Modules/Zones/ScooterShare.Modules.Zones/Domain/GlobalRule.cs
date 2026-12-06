namespace ScooterShare.Modules.Zones.Domain;

/// <summary>
/// A GBFS <c>global_rules</c> entry: what applies at a point no zone covers (typically "no ride may end outside the
/// service area").
/// </summary>
internal sealed class GlobalRule
{
    private GlobalRule()
    {
        VehicleTypeIds = [];
    }

    public GlobalRule(int position, GeofencingRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        Id = Guid.CreateVersion7();
        Position = position;
        VehicleTypeIds = [.. rule.VehicleTypeIds];
        RideStartAllowed = rule.RideStartAllowed;
        RideEndAllowed = rule.RideEndAllowed;
        RideThroughAllowed = rule.RideThroughAllowed;
        MaximumSpeedKph = rule.MaximumSpeedKph;
        StationParking = rule.StationParking;
    }

    public Guid Id { get; private set; }

    /// <summary>0-based place in the GBFS <c>global_rules</c> array; a smaller position wins.</summary>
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
