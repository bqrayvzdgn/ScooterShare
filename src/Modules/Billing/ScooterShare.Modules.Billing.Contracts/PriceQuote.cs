using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Billing.Contracts;

/// <summary>
/// A price shown to the rider. Rentals copies it into the rental (<c>quoted_*</c>), so a later plan change does not
/// alter a ride already started.
/// </summary>
/// <param name="PricingPlanId">Sent back in <c>RentalRequested</c>.</param>
/// <param name="UnlockFee">Charged once per ride.</param>
/// <param name="PerMinute">Charged per started minute.</param>
/// <param name="PreAuthorization">Held on the card when the ride is requested; released or captured at the end.</param>
public sealed record PriceQuote(Guid PricingPlanId, Money UnlockFee, Money PerMinute, Money PreAuthorization);
