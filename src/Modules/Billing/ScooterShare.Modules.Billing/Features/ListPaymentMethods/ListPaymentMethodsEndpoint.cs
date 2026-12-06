using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Auth;
using ScooterShare.Modules.Billing.Infrastructure;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.Features.ListPaymentMethods;

internal sealed record PaymentMethodsResponse(IReadOnlyList<PaymentMethodResponse> PaymentMethods);

internal sealed class ListPaymentMethodsHandler(BillingDbContext db)
{
    public async Task<PaymentMethodsResponse> HandleAsync(UserId userId, CancellationToken cancellationToken)
    {
        var methods = await db.PaymentMethods.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderByDescending(m => m.IsDefault)
            .ThenBy(m => m.CreatedAt)
            .ToListAsync(cancellationToken);
        return new PaymentMethodsResponse([.. methods.Select(PaymentMethodResponse.From)]);
    }
}

internal sealed class ListPaymentMethodsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/payment-methods", HandleAsync)
            .WithName("ListPaymentMethods")
            .WithTags("Payment methods")
            .WithSummary("List the signed-in rider's cards, default first")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>".
                Example response: {"paymentMethods":[{"id":"...","brand":"visa","last4":"4242","isDefault":true,"createdAt":"..."}]}
                """)
            .Produces<PaymentMethodsResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(ClaimsPrincipal principal, ListPaymentMethodsHandler handler, CancellationToken cancellationToken) =>
        principal.GetUserId() is { } userId
            ? Results.Ok(await handler.HandleAsync(UserId.From(userId), cancellationToken))
            : Results.Unauthorized();
}
