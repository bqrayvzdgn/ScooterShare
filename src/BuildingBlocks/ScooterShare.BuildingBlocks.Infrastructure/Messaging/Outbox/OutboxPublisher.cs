using System.Diagnostics;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Publishes one batch of a module's pending Outbox messages to RabbitMQ. This is the only place in the
/// code base that calls <see cref="IPublishEndpoint.Publish{T}(T, CancellationToken)"/>.
/// </summary>
/// <remarks>
/// Rows are locked with <c>FOR UPDATE SKIP LOCKED</c>, so several API instances can run the processor at
/// once without publishing the same row twice. A crash after publishing but before the commit means the
/// row is published again later: delivery is <em>at least once</em>, and the consumers' Inbox removes the
/// duplicates.
/// </remarks>
public sealed partial class OutboxPublisher<TContext>(
    TContext dbContext,
    IPublishEndpoint publishEndpoint,
    TimeProvider timeProvider,
    IOptions<OutboxOptions> options,
    ILogger<OutboxPublisher<TContext>> logger)
    where TContext : ModuleDbContext
{
    /// <returns>The number of messages taken from the Outbox (published or failed).</returns>
    public async Task<int> PublishPendingAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var messages = await dbContext.Set<OutboxMessage>()
            .FromSqlRaw(LockBatchSql(), settings.MaxAttempts, settings.BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            await PublishAsync(message, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return messages.Count;
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken) =>
        dbContext.Set<OutboxMessage>()
            .AsNoTracking()
            .CountAsync(m => m.ProcessedAt == null && m.Attempts < options.Value.MaxAttempts, cancellationToken);

    private async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // Continue the trace of the request that raised the event, across the transaction boundary.
        using var activity = MessagingTelemetry.ActivitySource.StartActivity(
            "outbox publish", ActivityKind.Producer, message.TraceParent);
        activity?.SetTag("messaging.message.id", message.Id);
        activity?.SetTag("scootershare.outbox.type", message.Type);

        try
        {
            var (integrationEvent, type) = IntegrationEventSerializer.Deserialize(message);

            // MessageId = EventId, so every redelivery carries the same id.
            await publishEndpoint.Publish(integrationEvent, type, context => context.MessageId = message.Id, cancellationToken);

            var now = timeProvider.GetUtcNow();
            message.MarkPublished(now);
            MessagingTelemetry.Published.Add(1);
            MessagingTelemetry.PublishLatency.Record((now - message.OccurredAt).TotalMilliseconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One bad message must not block the others; it is retried until MaxAttempts.
            message.MarkFailed(ex.Message);
            MessagingTelemetry.PublishFailed.Add(1);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            LogPublishFailed(logger, ex, message.Id, message.Type, message.Attempts);
        }
    }

    private string LockBatchSql()
    {
        // Table and schema names cannot be SQL parameters. They come from the EF model (code constants),
        // never from input; the values are passed as parameters {0} and {1}.
        var entityType = dbContext.Model.FindEntityType(typeof(OutboxMessage))!;
        var table = $"\"{entityType.GetSchema()}\".\"{entityType.GetTableName()}\"";
        return $$"""
            SELECT * FROM {{table}}
            WHERE processed_at IS NULL AND attempts < {0}
            ORDER BY occurred_at
            LIMIT {1}
            FOR UPDATE SKIP LOCKED
            """;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing outbox message {MessageId} ({MessageType}) failed, attempt {Attempt}")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid messageId, string messageType, int attempt);
}
