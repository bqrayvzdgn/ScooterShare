using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.Modules.Billing.Domain;

/// <summary>Every business error the module can return; the code ends up in the response's <c>type</c> field.</summary>
internal static class BillingErrors
{
    public static readonly Error InvalidCardToken = Error.Validation(
        "billing.invalid_card_token", "The card token is not known to the payment provider.");

    public static readonly Error InvalidPricingPlan = Error.Validation(
        "billing.invalid_pricing_plan", "Prices must not be negative, the pre-authorization must be positive, and the plan must start before it ends.");

    public static readonly Error InvalidPaymentTransition = Error.Conflict(
        "billing.invalid_payment_transition", "The operation is not allowed in the payment's current status.");

    public static readonly Error ConcurrentUpdate = Error.Conflict(
        "billing.concurrent_update", "Another request changed the same data; try again.");
}
