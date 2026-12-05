using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Infrastructure.Api;

namespace ScooterShare.Modules.Fleet.Features.GetNearbyVehicles;

internal sealed class GetNearbyVehiclesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/vehicles/nearby", HandleAsync)
            .WithName("GetNearbyVehicles")
            .WithTags("Vehicles")
            .WithSummary("List available vehicles around a point, closest first")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>". radiusM is optional (default from Fleet:Geo:DefaultRadiusM)
                and may not exceed Fleet:Geo:MaxRadiusM; vehicleTypeId optionally limits the search to one type.
                Only vehicles in the MDS "available" state are listed.
                Example: GET /vehicles/nearby?lat=40.9903&lon=29.0290&radiusM=500
                Example response: {"vehicles":[{"id":"...","code":"KDK-0007","vehicleTypeId":"...","lat":40.9911,"lon":29.0284,"distanceM":102,"batteryPct":83}]}
                """)
            .Produces<NearbyVehiclesResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(
        double lat,
        double lon,
        int? radiusM,
        Guid? vehicleTypeId,
        GetNearbyVehiclesHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetNearbyVehiclesQuery(lat, lon, radiusM, vehicleTypeId), cancellationToken);
        return result.IsFailure ? result.Error.ToProblem() : Results.Ok(result.Value);
    }
}
