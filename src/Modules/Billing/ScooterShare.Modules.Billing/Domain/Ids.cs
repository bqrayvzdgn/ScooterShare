using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Billing.Domain;

internal readonly record struct PricingPlanId(Guid Value) : IStronglyTypedId<PricingPlanId>
{
    public static PricingPlanId From(Guid value) => new(value);

    public static PricingPlanId New() => new(Guid.CreateVersion7());
}

internal readonly record struct PaymentMethodId(Guid Value) : IStronglyTypedId<PaymentMethodId>
{
    public static PaymentMethodId From(Guid value) => new(value);

    public static PaymentMethodId New() => new(Guid.CreateVersion7());
}

internal readonly record struct PaymentId(Guid Value) : IStronglyTypedId<PaymentId>
{
    public static PaymentId From(Guid value) => new(value);

    public static PaymentId New() => new(Guid.CreateVersion7());
}
