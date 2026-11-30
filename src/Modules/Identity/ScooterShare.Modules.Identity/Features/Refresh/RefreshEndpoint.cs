using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.Modules.Identity.Features.Shared;

namespace ScooterShare.Modules.Identity.Features.Refresh;

internal sealed class RefreshEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/auth/refresh", HandleAsync)
            .WithName("RefreshTokens")
            .WithTags("Auth")
            .WithSummary("Exchange a refresh token for a new pair of tokens")
            .WithDescription("""
                The refresh token is single-use: it is replaced by the one in the response. Presenting an already
                replaced token revokes every session of the user (it means a copy of the token leaked).
                Example request: {"refreshToken":"<token from login or the previous refresh>"}
                """)
            .Produces<AuthTokensResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .AllowAnonymous();
    }

    private static async Task<IResult> HandleAsync(RefreshRequest request, RefreshHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? result.Error.ToProblem() : Results.Ok(result.Value);
    }
}
