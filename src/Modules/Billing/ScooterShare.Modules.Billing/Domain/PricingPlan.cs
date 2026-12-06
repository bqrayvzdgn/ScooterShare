using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.Modules.Billing.Domain;

/// <summary>
/// The price of riding one vehicle type for a period (ARCHITECTURE.md §10). A plan never changes once riders may
/// have been quoted it: a new price is a new plan, and the old one gets a <see cref="ValidTo"/>.
/// </summary>
/// <remarks>
/// <see cref="VehicleTypeId"/> null makes it the default plan, used for any type without a plan of its own (K28):
/// vehicle type IDs differ per environment, so a seeded plan cannot name one.
/// </remarks>
internal sealed class PricingPlan : AggregateRoot<PricingPlanId>
{
    /// <summary>For EF Core, which cannot bind the <see cref="Money"/> parameters below.</summary>
    private PricingPlan()
        : base(default)
    {
        Currency = string.Empty;
    }

    private PricingPlan(PricingPlanId id, Guid? vehicleTypeId, Money unlockFee, Money perMinute, Money preAuthorization, DateTimeOffset validFrom, DateTimeOffset? validTo)
        : base(id)
    {
        VehicleTypeId = vehicleTypeId;
        Currency = unlockFee.Currency;
        UnlockFeeMinor = unlockFee.Minor;
        PerMinuteMinor = perMinute.Minor;
        PreAuthorizationMinor = preAuthorization.Minor;
        ValidFrom = validFrom;
        ValidTo = validTo;
    }

    public Guid? VehicleTypeId { get; private set; }

    public string Currency { get; private set; }

    public long UnlockFeeMinor { get; private set; }

    public long PerMinuteMinor { get; private set; }

    public long PreAuthorizationMinor { get; private set; }

    public DateTimeOffset ValidFrom { get; private set; }

    public DateTimeOffset? ValidTo { get; private set; }

    public Money UnlockFee => new(UnlockFeeMinor, Currency);

    public Money PerMinute => new(PerMinuteMinor, Currency);

    public Money PreAuthorization => new(PreAuthorizationMinor, Currency);

    public static Result<PricingPlan> Create(
        Guid? vehicleTypeId, Money unlockFee, Money perMinute, Money preAuthorization, DateTimeOffset validFrom, DateTimeOffset? validTo)
    {
        var sameCurrency = unlockFee.Currency == perMinute.Currency && perMinute.Currency == preAuthorization.Currency;
        if (!sameCurrency || unlockFee.Minor < 0 || perMinute.Minor < 0 || preAuthorization.Minor <= 0 || validTo <= validFrom)
        {
            return BillingErrors.InvalidPricingPlan;
        }

        return new PricingPlan(PricingPlanId.New(), vehicleTypeId, unlockFee, perMinute, preAuthorization, validFrom, validTo);
    }

    /// <summary>From <see cref="ValidFrom"/> (inclusive) to <see cref="ValidTo"/> (exclusive).</summary>
    public bool IsActiveAt(DateTimeOffset at) => at >= ValidFrom && (ValidTo is null || at < ValidTo);
}
