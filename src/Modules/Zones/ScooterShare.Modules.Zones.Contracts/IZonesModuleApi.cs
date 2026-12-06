using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Contracts;

namespace ScooterShare.Modules.Zones.Contracts;

/// <summary>Read-only questions other modules may ask Zones synchronously (ARCHITECTURE.md §7.2).</summary>
public interface IZonesModuleApi
{
    /// <summary>
    /// Which geofencing rule applies to a vehicle of type <paramref name="type"/> at <paramref name="point"/>
    /// right now (GBFS precedence, ARCHITECTURE.md §6). <see cref="ZoneRuleEvaluation.RideEndAllowed"/> forgives
    /// GPS error up to <paramref name="accuracyM"/> metres, capped by configuration (§9.3, K27).
    /// </summary>
    /// <param name="accuracyM">The fix's horizontal accuracy in metres; 0 means "take the point exactly".</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="accuracyM"/> is negative, NaN or infinite.</exception>
    Task<ZoneRuleEvaluation> EvaluateAsync(GeoPoint point, double accuracyM, VehicleTypeId type, CancellationToken cancellationToken);
}
