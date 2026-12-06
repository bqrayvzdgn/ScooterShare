namespace ScooterShare.Modules.Zones.Contracts;

/// <summary>Where the answer of <see cref="IZonesModuleApi.EvaluateAsync"/> came from.</summary>
public enum ZoneRuleSource
{
    /// <summary>A zone covering the point had a rule for the vehicle type.</summary>
    Zone,

    /// <summary>No zone applied; the feed's <c>global_rules</c> did.</summary>
    Global,

    /// <summary>No geofencing feed has been imported: nothing is restricted.</summary>
    NotConfigured,
}

/// <summary>The geofencing rule in force for one vehicle type at one point (GBFS rule fields).</summary>
public sealed record ZoneRuleEvaluation
{
    public required bool RideStartAllowed { get; init; }

    /// <summary>Includes the GPS tolerance: true if ending is allowed anywhere within <see cref="EndToleranceM"/> of the point.</summary>
    public required bool RideEndAllowed { get; init; }

    public required bool RideThroughAllowed { get; init; }

    /// <summary>Null means no zone speed limit.</summary>
    public int? MaximumSpeedKph { get; init; }

    public required bool StationParking { get; init; }

    public required ZoneRuleSource Source { get; init; }

    /// <summary>The zone whose rule applied; null for <see cref="ZoneRuleSource.Global"/> and <see cref="ZoneRuleSource.NotConfigured"/>.</summary>
    public Guid? ZoneId { get; init; }

    public string? ZoneName { get; init; }

    /// <summary>The radius in metres the end check forgave: <c>min(accuracyM, EndToleranceMaxM)</c>.</summary>
    public required double EndToleranceM { get; init; }
}
