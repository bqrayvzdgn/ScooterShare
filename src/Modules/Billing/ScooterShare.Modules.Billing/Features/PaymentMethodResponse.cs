using ScooterShare.Modules.Billing.Domain;

namespace ScooterShare.Modules.Billing.Features;

internal sealed record PaymentMethodResponse(Guid Id, string Brand, string Last4, bool IsDefault, DateTimeOffset CreatedAt)
{
    public static PaymentMethodResponse From(PaymentMethod method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return new PaymentMethodResponse(method.Id.Value, method.Brand, method.Last4, method.IsDefault, method.CreatedAt);
    }
}
