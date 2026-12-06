using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Billing.Contracts;
using ScooterShare.Modules.Billing.Domain;
using ScooterShare.Modules.Billing.Infrastructure;
using ScooterShare.Modules.Billing.Payments;
using ScooterShare.Modules.Identity.Contracts;
using ScooterShare.Modules.Rentals.Contracts;

namespace ScooterShare.Modules.Billing.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>billing.rental-requested</c>. Holds the plan's pre-authorization on the rider's default card and
/// records the outcome; the Outbox then tells Rentals (<c>PaymentAuthorized</c> / <c>PaymentAuthorizationFailed</c>).
/// </summary>
/// <remarks>
/// "What if this message comes twice?" (K28)
/// <list type="bullet">
/// <item>Same event id: the Inbox skips it, the provider is not called.</item>
/// <item>Same rental, new event id: the existing payment row is found and nothing happens.</item>
/// <item>Both at the same moment: the second insert waits on the unique <c>rental_id</c> index, fails, and the
/// retry finds the row.</item>
/// <item>The process dies after the provider answered but before the commit: the retry sends the same idempotency
/// key, so the provider returns the same hold instead of blocking the money twice.</item>
/// </list>
/// </remarks>
internal sealed partial class RentalRequestedConsumer : IdempotentConsumer<RentalRequested, BillingDbContext>
{
    private readonly IPaymentProvider _provider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RentalRequestedConsumer> _logger;

    public RentalRequestedConsumer(BillingDbContext dbContext, IPaymentProvider provider, TimeProvider timeProvider, ILogger<RentalRequestedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _provider = provider;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task HandleAsync(RentalRequested message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (await DbContext.Payments.AnyAsync(p => p.RentalId == message.RentalId, cancellationToken))
        {
            LogAlreadyHandled(_logger, message.RentalId);
            return;
        }

        var payment = await AuthorizeAsync(message, cancellationToken);
        DbContext.Payments.Add(payment);
        BillingTelemetry.Authorizations.Add(1, new KeyValuePair<string, object?>("outcome", payment.FailureReason ?? "authorized"));
    }

    private async Task<Payment> AuthorizeAsync(RentalRequested message, CancellationToken cancellationToken)
    {
        var userId = new UserId(message.UserId);
        var now = _timeProvider.GetUtcNow();

        var plan = await DbContext.PricingPlans.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == new PricingPlanId(message.PricingPlanId), cancellationToken);
        if (plan is null)
        {
            return Payment.Failed(message.RentalId, userId, PaymentFailureReasons.PricingPlanNotFound, amount: null, now);
        }

        var card = await DbContext.PaymentMethods.AsNoTracking()
            .SingleOrDefaultAsync(m => m.UserId == userId && m.IsDefault, cancellationToken);
        if (card is null)
        {
            return Payment.Failed(message.RentalId, userId, PaymentFailureReasons.NoPaymentMethod, plan.PreAuthorization, now);
        }

        // A provider outage throws: the transaction rolls back and MassTransit retries with the same key.
        var started = _timeProvider.GetTimestamp();
        var result = await _provider.AuthorizeAsync(card.ProviderToken, plan.PreAuthorization, Payment.AuthorizeKey(message.RentalId), cancellationToken);
        BillingTelemetry.ProviderLatency.Record(_timeProvider.GetElapsedTime(started).TotalMilliseconds);

        return result.Approved
            ? Payment.Authorized(message.RentalId, userId, plan.PreAuthorization, result.AuthorizationId!, now)
            : Payment.Failed(message.RentalId, userId, PaymentFailureReasons.Declined, plan.PreAuthorization, now);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId} already has a payment; ignoring the repeated request")]
    private static partial void LogAlreadyHandled(ILogger logger, Guid rentalId);
}
