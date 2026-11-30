using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.Modules.Identity.Features.Shared;

namespace ScooterShare.Modules.Identity.Features.Register;

internal sealed class RegisterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/auth/register", HandleAsync)
            .WithName("Register")
            .WithTags("Auth")
            .WithSummary("Create an account")
            .WithDescription("""
                Creates an account and publishes the UserRegistered event. The e-mail address is unique, ignoring case.
                Example request: {"email":"ada@example.com","password":"correct horse battery","displayName":"Ada"}
                """)
            .Produces<UserResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AllowAnonymous();
    }

    private static async Task<IResult> HandleAsync(RegisterRequest request, RegisterHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure
            ? result.Error.ToProblem()
            : Results.Json(result.Value, statusCode: StatusCodes.Status201Created);
    }
}
