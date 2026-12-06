using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Auth;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.Features.AddPaymentMethod;

internal sealed class AddPaymentMethodEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/payment-methods", HandleAsync)
            .WithName("AddPaymentMethod")
            .WithTags("Payment methods")
            .WithSummary("Register a card by its payment-provider token")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>". The client sends the card to the payment provider and
                posts only the token it got back; this API never sees a card number. Test tokens of the fake provider:
                tok_visa, tok_mastercard, tok_decline (registers, but every pre-authorization is declined).
                The first card becomes the default. Posting a card that is already registered returns it with 200.
                Example: POST /payment-methods {"token":"tok_visa"}
                Example response (201): {"id":"...","brand":"visa","last4":"4242","isDefault":true,"createdAt":"2026-12-06T12:00:00+00:00"}
                """)
            .Produces<PaymentMethodResponse>(StatusCodes.Status201Created)
            .Produces<PaymentMethodResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(
        AddPaymentMethodRequest request, ClaimsPrincipal principal, AddPaymentMethodHandler handler, CancellationToken cancellationToken)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return Results.Unauthorized();
        }

        var result = await handler.HandleAsync(UserId.From(userId), request, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error.ToProblem();
        }

        return result.Value.Created
            ? Results.Json(result.Value.PaymentMethod, statusCode: StatusCodes.Status201Created)
            : Results.Ok(result.Value.PaymentMethod);
    }
}
