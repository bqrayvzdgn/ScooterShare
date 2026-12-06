using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Billing.Infrastructure;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>billing.user-registered</c>. Creates the customer record. Twice the same message: the Inbox skips it;
/// the same user under a new event id: the insert does nothing.
/// </summary>
internal sealed class UserRegisteredConsumer : IdempotentConsumer<UserRegistered, BillingDbContext>
{
    private readonly TimeProvider _timeProvider;

    public UserRegisteredConsumer(BillingDbContext dbContext, TimeProvider timeProvider, ILogger<UserRegisteredConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _timeProvider = timeProvider;
    }

    protected override Task HandleAsync(UserRegistered message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return Customers.EnsureAsync(DbContext, new UserId(message.UserId), _timeProvider.GetUtcNow(), cancellationToken);
    }
}
