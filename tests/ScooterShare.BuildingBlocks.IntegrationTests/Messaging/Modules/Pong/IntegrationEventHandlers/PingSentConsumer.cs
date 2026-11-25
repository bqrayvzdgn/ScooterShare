using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Ping;

namespace ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Pong.IntegrationEventHandlers;

/// <summary>Queue: <c>pong.ping-sent</c>. Idempotent through <see cref="IdempotentConsumer{TMessage, TContext}"/>.</summary>
internal sealed class PingSentConsumer(
    PongDbContext dbContext,
    TimeProvider timeProvider,
    FailureInjector failures,
    ILogger<PingSentConsumer> logger)
    : IdempotentConsumer<PingSent, PongDbContext>(dbContext, timeProvider, logger)
{
    protected override async Task HandleAsync(PingSent message, CancellationToken cancellationToken)
    {
        if (failures.ShouldFail(message.Message))
        {
            throw new InvalidOperationException("Injected failure.");
        }

        // Deliberately not idempotent on its own: without the Inbox a duplicate would bump TimesApplied.
        var existing = await DbContext.ReceivedPings.FindAsync([message.PingId], cancellationToken);
        if (existing is null)
        {
            DbContext.ReceivedPings.Add(new ReceivedPing(message.PingId, message.Message));
        }
        else
        {
            existing.ApplyAgain();
        }
    }
}
