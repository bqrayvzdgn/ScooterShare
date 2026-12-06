using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Billing.Contracts;

/// <summary>The pre-authorization for a rental is held on the rider's card; Rentals goes on to unlock (§8.2).</summary>
public sealed record PaymentAuthorized : IntegrationEvent
{
    public required Guid RentalId { get; init; }

    /// <summary>The payment provider's reference for the hold.</summary>
    public required string AuthorizationId { get; init; }

    public required long AmountMinor { get; init; }

    public required string Currency { get; init; }
}

/// <summary>No pre-authorization could be placed; Rentals cancels the rental.</summary>
public sealed record PaymentAuthorizationFailed : IntegrationEvent
{
    public required Guid RentalId { get; init; }

    /// <summary>One of <see cref="PaymentFailureReasons"/>.</summary>
    public required string Reason { get; init; }
}

/// <summary>Values of <see cref="PaymentAuthorizationFailed.Reason"/>.</summary>
public static class PaymentFailureReasons
{
    /// <summary>The rider has no default card.</summary>
    public const string NoPaymentMethod = "no_payment_method";

    /// <summary>The quoted plan does not exist (a bug in the caller, or a plan deleted by hand).</summary>
    public const string PricingPlanNotFound = "pricing_plan_not_found";

    /// <summary>The card issuer refused the hold.</summary>
    public const string Declined = "declined";
}
