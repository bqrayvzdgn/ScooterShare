using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Billing.Infrastructure;
using ScooterShare.Modules.Rentals.Contracts;

namespace ScooterShare.Modules.Billing.IntegrationEventHandlers;

/// <summary>Queue: <c>billing.rental-unlock-failed</c>. The ride did not happen, so the hold is released (see <see cref="PreAuthorizationRelease"/>).</summary>
internal sealed class RentalUnlockFailedConsumer : IdempotentConsumer<RentalUnlockFailed, BillingDbContext>
{
    private readonly PreAuthorizationRelease _release;

    public RentalUnlockFailedConsumer(BillingDbContext dbContext, PreAuthorizationRelease release, TimeProvider timeProvider, ILogger<RentalUnlockFailedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _release = release;
    }

    protected override Task HandleAsync(RentalUnlockFailed message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return _release.ReleaseAsync(DbContext, message.RentalId, cancellationToken);
    }
}
