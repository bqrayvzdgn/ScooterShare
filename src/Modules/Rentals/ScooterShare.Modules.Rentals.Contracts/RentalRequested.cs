using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Rentals.Contracts;

/// <summary>
/// A rider asked to rent a vehicle and the rental was stored as <c>payment_pending</c> (ARCHITECTURE.md §8.2).
/// Billing places the pre-authorization from it and answers with <c>PaymentAuthorized</c> or
/// <c>PaymentAuthorizationFailed</c>. The schema only ever grows (a breaking change needs a V2).
/// </summary>
/// <remarks>Published by the Rentals module (4.2); the contract exists earlier so Billing (4.1) can consume it.</remarks>
public sealed record RentalRequested : IntegrationEvent
{
    public required Guid RentalId { get; init; }

    public required Guid UserId { get; init; }

    public required Guid VehicleId { get; init; }

    /// <summary>The plan quoted to the rider (<c>IBillingModuleApi.GetQuoteAsync</c>); its pre-authorization amount is held.</summary>
    public required Guid PricingPlanId { get; init; }
}
