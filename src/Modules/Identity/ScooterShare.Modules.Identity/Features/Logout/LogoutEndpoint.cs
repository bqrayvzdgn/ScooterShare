using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Infrastructure.Api;

namespace ScooterShare.Modules.Identity.Features.Logout;

internal sealed class LogoutEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // No access token required: it may already have expired, and the refresh token is the credential here.
        app.MapPost("/auth/logout", HandleAsync)
            .WithName("Logout")
            .WithTags("Auth")
            .WithSummary("Revoke a refresh token")
            .WithDescription("""
                Ends the session that owns the refresh token. Idempotent: an unknown or already revoked token also returns 204.
                Example request: {"refreshToken":"<token from login or refresh>"}
                """)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .AllowAnonymous();
    }

    private static async Task<IResult> HandleAsync(LogoutRequest request, LogoutHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? result.Error.ToProblem() : Results.NoContent();
    }
}
