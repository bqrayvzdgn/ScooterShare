using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Billing.Payments;

/// <summary>What the provider knows about a card token.</summary>
internal sealed record CardDetails(string Brand, string Last4);

/// <summary>The answer to a hold request. A decline is a normal answer, not an exception.</summary>
internal sealed record AuthorizationResult(bool Approved, string? AuthorizationId, string? DeclineCode)
{
    public static AuthorizationResult Approve(string authorizationId) => new(true, authorizationId, null);

    public static AuthorizationResult Decline(string code) => new(false, null, code);
}

/// <summary>The provider could not be reached or answered with an error; the caller retries later.</summary>
internal sealed class PaymentProviderUnavailableException(string message) : Exception(message);

/// <summary>
/// The payment provider at the system boundary (a Stripe/iyzico-like service). Every call that moves money takes an
/// idempotency key: sending the same key again returns the first answer instead of doing the work twice, which is
/// what makes a retried message safe (K28).
/// </summary>
internal interface IPaymentProvider
{
    /// <summary>Null when the token is unknown.</summary>
    Task<CardDetails?> DescribeCardAsync(string token, CancellationToken cancellationToken);

    /// <exception cref="PaymentProviderUnavailableException">The provider is down; nothing is known about the hold.</exception>
    Task<AuthorizationResult> AuthorizeAsync(string token, Money amount, string idempotencyKey, CancellationToken cancellationToken);

    /// <exception cref="PaymentProviderUnavailableException">The provider is down; the hold may still be in place.</exception>
    Task ReleaseAsync(string authorizationId, string idempotencyKey, CancellationToken cancellationToken);
}
