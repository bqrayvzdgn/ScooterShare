using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.Modules.Identity.Features.Shared;

namespace ScooterShare.Modules.Identity.Features.Login;

internal sealed class LoginEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/auth/login", HandleAsync)
            .WithName("Login")
            .WithTags("Auth")
            .WithSummary("Exchange e-mail and password for tokens")
            .WithDescription("""
                Returns a short-lived access token (send it as "Authorization: Bearer ...") and a refresh token.
                A wrong password and an unknown e-mail give the same 401 answer on purpose.
                Example request: {"email":"ada@example.com","password":"correct horse battery"}
                """)
            .Produces<AuthTokensResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .AllowAnonymous();
    }

    private static async Task<IResult> HandleAsync(LoginRequest request, LoginHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? result.Error.ToProblem() : Results.Ok(result.Value);
    }
}
