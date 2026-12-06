using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Zones.Contracts;
using ScooterShare.Modules.Zones.Domain;

namespace ScooterShare.Modules.Zones.Features.EvaluateZone;

/// <summary>
/// The same question Rentals asks through <see cref="IZonesModuleApi"/>, over HTTP: lets a person try a point on the
/// map from Swagger or Postman.
/// </summary>
internal sealed class EvaluateZoneEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/zones/evaluate", HandleAsync)
            .WithName("EvaluateZone")
            .WithTags("Zones")
            .WithSummary("Show the geofencing rule that applies to a vehicle type at a point")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>". accuracyM is the GPS accuracy in metres (0 = exact point);
                rideEndAllowed forgives up to min(accuracyM, Zones:Evaluation:EndToleranceMaxM) metres of GPS error.
                source is "zone", "global" (no zone applies, the feed's global_rules do) or "not_configured" (nothing imported).
                Example: GET /zones/evaluate?lat=40.9925&lon=29.0235&accuracyM=8&vehicleTypeId=0193a8f2-0000-7000-8000-000000000001
                Example response: {"rideStartAllowed":false,"rideEndAllowed":false,"rideThroughAllowed":false,"maximumSpeedKph":null,
                "stationParking":false,"source":"zone","zoneId":"...","zoneName":"Kadıköy Rıhtım yaya bölgesi","endToleranceM":8}
                """)
            .Produces<ZoneRuleEvaluation>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(
        double lat,
        double lon,
        double accuracyM,
        Guid vehicleTypeId,
        IZonesModuleApi zones,
        CancellationToken cancellationToken)
    {
        if (!GeoPoint.IsValid(lat, lon))
        {
            return ZonesErrors.InvalidCoordinates.ToProblem();
        }

        if (!double.IsFinite(accuracyM) || accuracyM < 0)
        {
            return ZonesErrors.InvalidAccuracy.ToProblem();
        }

        var evaluation = await zones.EvaluateAsync(new GeoPoint(lat, lon), accuracyM, new VehicleTypeId(vehicleTypeId), cancellationToken);
        return Results.Ok(evaluation);
    }
}
