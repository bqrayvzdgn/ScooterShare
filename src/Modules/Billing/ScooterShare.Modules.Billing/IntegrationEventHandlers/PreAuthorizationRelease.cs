using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ScooterShare.Modules.Billing.Domain;
using ScooterShare.Modules.Billing.Infrastructure;
using ScooterShare.Modules.Billing.Payments;

namespace ScooterShare.Modules.Billing.IntegrationEventHandlers;

/// <summary>Gives a rental's hold back to the rider; shared by every "the ride did not happen" event.</summary>
/// <remarks>
/// Idempotent on its own: only an <c>authorized</c> payment is released, so a repeat finds it <c>released</c> and
/// stops; the provider call carries the same key, so even a retry after a crash releases once. A rental with no
/// payment (it failed before a hold existed) has nothing to release.
/// </remarks>
internal sealed partial class PreAuthorizationRelease(IPaymentProvider provider, TimeProvider timeProvider, ILogger<PreAuthorizationRelease> logger)
{
    public async Task ReleaseAsync(BillingDbContext db, Guid rentalId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.RentalId == rentalId, cancellationToken);
        if (payment is not { Status: PaymentStatus.Authorized })
        {
            LogNothingToRelease(logger, rentalId, payment?.Status);
            return;
        }

        await provider.ReleaseAsync(payment.ProviderRef!, Payment.ReleaseKey(rentalId), cancellationToken);
        payment.Release(timeProvider.GetUtcNow());
        BillingTelemetry.Releases.Add(1);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId} has no held pre-authorization (payment status: {Status}, empty = no payment); nothing to release")]
    private static partial void LogNothingToRelease(ILogger logger, Guid rentalId, PaymentStatus? status);
}
