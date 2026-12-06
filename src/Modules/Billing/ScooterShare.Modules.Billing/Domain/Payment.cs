using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.Domain;

internal enum PaymentStatus
{
    /// <summary>The pre-authorization is held on the card.</summary>
    Authorized,

    /// <summary>No hold could be placed; nothing to release.</summary>
    Failed,

    /// <summary>The hold was given back (unlock failed, reservation dropped).</summary>
    Released,
}

internal sealed record PaymentAuthorizedDomainEvent(Guid RentalId, string AuthorizationId, Money Amount, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record PaymentAuthorizationFailedDomainEvent(Guid RentalId, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The money side of one rental: one row per rental (<c>rental_id</c> is unique), so a duplicate
/// <c>RentalRequested</c> can never hold the card twice (K28).
/// </summary>
internal sealed class Payment : AggregateRoot<PaymentId>
{
    public const int MaxReasonLength = 50;
    public const int MaxProviderRefLength = 100;

    /// <summary>For EF Core.</summary>
    private Payment()
        : base(default)
    {
        IdempotencyKey = string.Empty;
    }

    private Payment(PaymentId id, Guid rentalId, UserId userId, PaymentStatus status, DateTimeOffset now)
        : base(id)
    {
        RentalId = rentalId;
        UserId = userId;
        Status = status;
        IdempotencyKey = AuthorizeKey(rentalId);
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid RentalId { get; private set; }

    public UserId UserId { get; private set; }

    public PaymentStatus Status { get; private set; }

    /// <summary>Null when the payment failed before an amount was known (no plan).</summary>
    public long? AuthorizedMinor { get; private set; }

    public string? Currency { get; private set; }

    /// <summary>The provider's authorization id; needed to release or capture the hold.</summary>
    public string? ProviderRef { get; private set; }

    public string? FailureReason { get; private set; }

    /// <summary>What the provider got for the hold: the same key on a retry returns the same hold, not a new one.</summary>
    public string IdempotencyKey { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static string AuthorizeKey(Guid rentalId) => $"{rentalId}:authorize";

    public static string ReleaseKey(Guid rentalId) => $"{rentalId}:release";

    public static Payment Authorized(Guid rentalId, UserId userId, Money amount, string authorizationId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authorizationId);
        var payment = new Payment(PaymentId.New(), rentalId, userId, PaymentStatus.Authorized, now)
        {
            AuthorizedMinor = amount.Minor,
            Currency = amount.Currency,
            ProviderRef = authorizationId,
        };
        payment.Raise(new PaymentAuthorizedDomainEvent(rentalId, authorizationId, amount, now));
        return payment;
    }

    public static Payment Failed(Guid rentalId, UserId userId, string reason, Money? amount, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var payment = new Payment(PaymentId.New(), rentalId, userId, PaymentStatus.Failed, now)
        {
            AuthorizedMinor = amount?.Minor,
            Currency = amount?.Currency,
            FailureReason = reason,
        };
        payment.Raise(new PaymentAuthorizationFailedDomainEvent(rentalId, reason, now));
        return payment;
    }

    /// <summary>Only a held authorization can be released.</summary>
    public Result Release(DateTimeOffset now)
    {
        if (Status != PaymentStatus.Authorized)
        {
            return BillingErrors.InvalidPaymentTransition;
        }

        Status = PaymentStatus.Released;
        UpdatedAt = now;
        return Result.Success();
    }
}
