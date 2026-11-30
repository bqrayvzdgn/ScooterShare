using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Auth;
using ScooterShare.Modules.Identity.Contracts;
using ScooterShare.Modules.Identity.Features.Shared;

namespace ScooterShare.Modules.Identity.Features.GetMe;

internal sealed class GetMeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/users/me", HandleAsync)
            .WithName("GetMe")
            .WithTags("Users")
            .WithSummary("Get the signed-in user's profile")
            .WithDescription("Requires \"Authorization: Bearer <access token>\". Example response: {\"id\":\"...\",\"email\":\"ada@example.com\",\"displayName\":\"Ada\",\"createdAt\":\"2026-11-30T10:00:00+00:00\"}")
            .Produces<UserResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(ClaimsPrincipal principal, GetMeHandler handler, CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var result = await handler.HandleAsync(UserId.From(userId.Value), cancellationToken);
        return result.IsFailure ? result.Error.ToProblem() : Results.Ok(result.Value);
    }
}
