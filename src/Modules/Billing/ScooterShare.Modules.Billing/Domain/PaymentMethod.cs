using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.Domain;

/// <summary>
/// A card the rider registered. We never see the card number: the client hands the card to the payment provider,
/// gets a token back, and only the token (plus brand and last four digits, for display) is stored here.
/// </summary>
internal sealed class PaymentMethod
{
    public const int MaxTokenLength = 100;
    public const int MaxBrandLength = 20;
    public const int Last4Length = 4;

    private PaymentMethod(PaymentMethodId id, UserId userId, string providerToken, string brand, string last4, bool isDefault, DateTimeOffset createdAt)
    {
        Id = id;
        UserId = userId;
        ProviderToken = providerToken;
        Brand = brand;
        Last4 = last4;
        IsDefault = isDefault;
        CreatedAt = createdAt;
    }

    public PaymentMethodId Id { get; private set; }

    public UserId UserId { get; private set; }

    public string ProviderToken { get; private set; }

    public string Brand { get; private set; }

    public string Last4 { get; private set; }

    /// <summary>The card pre-authorizations are placed on. The first card a user adds becomes the default.</summary>
    public bool IsDefault { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static PaymentMethod Add(UserId userId, string providerToken, string brand, string last4, bool isDefault, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(brand);
        ArgumentException.ThrowIfNullOrWhiteSpace(last4);
        return new PaymentMethod(PaymentMethodId.New(), userId, providerToken, brand, last4, isDefault, now);
    }
}
