using Microsoft.AspNetCore.Routing;

namespace ScooterShare.BuildingBlocks.Infrastructure.Api;

/// <summary>
/// One HTTP feature = one endpoint class (vertical slice). Modules keep these internal;
/// <see cref="EndpointExtensions.MapEndpointsFromAssembly"/> discovers and maps them.
/// </summary>
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}
