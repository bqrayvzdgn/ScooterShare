using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>
/// Base class for every integration event consumer (<c>&lt;Event&gt;Consumer</c> in a module's
/// <c>IntegrationEventHandlers/</c> folder). It makes the consumer idempotent with the Inbox pattern:
/// </summary>
/// <remarks>
/// <list type="number">
/// <item>Open a transaction on the module's own database.</item>
/// <item>Insert <c>(EventId, consumer)</c> into <c>inbox_messages</c>. A unique violation means this consumer
/// already processed the message, so it is acknowledged and skipped. If two copies arrive at the same
/// time, PostgreSQL makes the second insert wait for the first transaction and then fail.</item>
/// <item>Run <see cref="HandleAsync"/>; its changes (and any Outbox rows its aggregates produce) commit
/// together with the Inbox row. If the handler throws, everything rolls back and MassTransit retries.</item>
/// </list>
/// </remarks>
public abstract partial class IdempotentConsumer<TMessage, TContext> : IConsumer<TMessage>
    where TMessage : class, IIntegrationEvent
    where TContext : ModuleDbContext
{
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    protected IdempotentConsumer(TContext dbContext, TimeProvider timeProvider, ILogger logger)
    {
        DbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected TContext DbContext { get; }

    /// <summary>Stable consumer name stored in the Inbox; renaming the class means messages are processed again.</summary>
    protected virtual string ConsumerName => GetType().FullName!;

    public async Task Consume(ConsumeContext<TMessage> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var message = context.Message;

        await using var transaction = await DbContext.Database.BeginTransactionAsync(cancellationToken);

        DbContext.Set<InboxMessage>().Add(new InboxMessage(message.EventId, ConsumerName, _timeProvider.GetUtcNow()));
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            MessagingTelemetry.DuplicatesSkipped.Add(1);
            LogDuplicate(_logger, message.EventId, ConsumerName);
            return; // disposing the transaction rolls it back
        }

        await HandleAsync(message, cancellationToken);
        await DbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Applies the event to the module's data. Do not commit; the base class does.</summary>
    protected abstract Task HandleAsync(TMessage message, CancellationToken cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {MessageId} already processed by {Consumer}; skipping")]
    private static partial void LogDuplicate(ILogger logger, Guid messageId, string consumer);
}
