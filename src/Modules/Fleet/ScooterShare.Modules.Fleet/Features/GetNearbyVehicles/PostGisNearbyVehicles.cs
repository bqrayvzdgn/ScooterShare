using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Infrastructure.Geo;

namespace ScooterShare.Modules.Fleet.Features.GetNearbyVehicles;

/// <summary>
/// The same search as <see cref="FleetGeoIndex.SearchAsync"/>, answered by PostgreSQL. Used only when Redis is
/// unreachable: slower, but always correct because it reads the source of truth.
/// </summary>
/// <remarks>
/// PostGIS functions used here:
/// <list type="bullet">
/// <item><c>ST_MakePoint(lon, lat)</c> builds a point (longitude first); <c>ST_SetSRID(..., 4326)</c> says it is a
/// GPS coordinate.</item>
/// <item><c>::geography</c> switches from flat-plane maths to the earth's surface, so distances are in metres.</item>
/// <item><c>ST_DWithin(a, b, metres)</c> is the "within radius" filter; it can use the partial GiST index
/// <c>ix_vehicles_available_location</c> from the AddVehicleLocation migration.</item>
/// <item><c>ST_Distance</c> gives the distance used for sorting; <c>ST_Y</c>/<c>ST_X</c> read latitude/longitude back.</item>
/// </list>
/// The query is an interpolated string, but EF turns every <c>{value}</c> into a SQL parameter: no string
/// concatenation, no injection.
/// </remarks>
internal sealed class PostGisNearbyVehicles(FleetDbContext db)
{
    private const string AvailableState = "available";

    public async Task<IReadOnlyList<NearbyVehicle>> SearchAsync(
        GeoPoint center, int radiusM, VehicleTypeId? typeId, int maxResults, CancellationToken cancellationToken)
    {
        Guid? typeFilter = typeId?.Value;
        var rows = await db.Database.SqlQuery<NearbyVehicleRow>($"""
            SELECT v.id AS vehicle_id,
                   v.vehicle_type_id,
                   v.code,
                   v.battery_pct,
                   ST_Y(v.last_location) AS lat,
                   ST_X(v.last_location) AS lon,
                   ST_Distance(v.last_location::geography, c.point) AS distance_m
            FROM fleet.vehicles v
            CROSS JOIN (SELECT ST_SetSRID(ST_MakePoint({center.Lon}, {center.Lat}), 4326)::geography AS point) c
            WHERE v.vehicle_state = {AvailableState}
              AND v.last_location IS NOT NULL
              AND ST_DWithin(v.last_location::geography, c.point, {(double)radiusM})
              AND ({typeFilter}::uuid IS NULL OR v.vehicle_type_id = {typeFilter})
            ORDER BY distance_m
            LIMIT {maxResults}
            """).ToListAsync(cancellationToken);

        return rows.Select(r => new NearbyVehicle(
            new VehicleId(r.VehicleId),
            new VehicleTypeId(r.VehicleTypeId),
            r.Code,
            r.BatteryPct,
            new GeoPoint(r.Lat, r.Lon),
            r.DistanceM)).ToList();
    }

    /// <summary>Column names follow the snake_case convention of the module's DbContext.</summary>
    internal sealed record NearbyVehicleRow(Guid VehicleId, Guid VehicleTypeId, string Code, int? BatteryPct, double Lat, double Lon, double DistanceM);
}
