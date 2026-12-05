using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;
using ScooterShare.Modules.Fleet.Infrastructure.Geo;
using StackExchange.Redis;

namespace ScooterShare.Modules.Fleet.Features.GetNearbyVehicles;

internal sealed record GetNearbyVehiclesQuery(double Lat, double Lon, int? RadiusM, Guid? VehicleTypeId);

internal sealed record NearbyVehicleResponse(
    Guid Id,
    string Code,
    Guid VehicleTypeId,
    double Lat,
    double Lon,
    int DistanceM,
    int? BatteryPct);

internal sealed record NearbyVehiclesResponse(IReadOnlyList<NearbyVehicleResponse> Vehicles);

/// <summary>Answers from Redis; if Redis is unreachable, answers the same question from PostGIS.</summary>
internal sealed partial class GetNearbyVehiclesHandler(
    FleetGeoIndex geoIndex,
    PostGisNearbyVehicles postGis,
    IOptions<FleetGeoOptions> options,
    ILogger<GetNearbyVehiclesHandler> logger)
{
    public async Task<Result<NearbyVehiclesResponse>> HandleAsync(GetNearbyVehiclesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var settings = options.Value;

        if (!GeoPoint.IsValid(query.Lat, query.Lon))
        {
            return FleetErrors.InvalidCoordinates;
        }

        var radiusM = query.RadiusM ?? settings.DefaultRadiusM;
        if (radiusM <= 0 || radiusM > settings.MaxRadiusM)
        {
            return FleetErrors.InvalidSearchRadius;
        }

        var center = new GeoPoint(query.Lat, query.Lon);
        VehicleTypeId? typeId = query.VehicleTypeId is { } id ? new VehicleTypeId(id) : null;

        IReadOnlyList<NearbyVehicle> vehicles;
        try
        {
            vehicles = await geoIndex.SearchAsync(center, radiusM, typeId, settings.MaxResults, cancellationToken);
        }
        catch (Exception ex) when (ex is RedisException or RedisTimeoutException)
        {
            FleetTelemetry.NearbyFallbacks.Add(1);
            LogFallback(logger, ex);
            vehicles = await postGis.SearchAsync(center, radiusM, typeId, settings.MaxResults, cancellationToken);
        }

        return new NearbyVehiclesResponse(vehicles.Select(v => new NearbyVehicleResponse(
            v.VehicleId.Value,
            v.Code,
            v.VehicleTypeId.Value,
            v.Location.Lat,
            v.Location.Lon,
            (int)Math.Round(v.DistanceM, MidpointRounding.AwayFromZero),
            v.BatteryPct)).ToList());
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Redis is unavailable; nearby vehicles are served from PostGIS")]
    private static partial void LogFallback(ILogger logger, Exception exception);
}
