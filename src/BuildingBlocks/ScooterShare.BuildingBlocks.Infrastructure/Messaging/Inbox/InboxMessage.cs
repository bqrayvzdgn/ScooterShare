namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>
/// Records that <see cref="Consumer"/> has processed message <see cref="MessageId"/>. The primary key
/// <c>(message_id, consumer)</c> turns a redelivered message into a unique violation, which is how a
/// consumer recognises a duplicate (ARCHITECTURE.md §13).
/// </summary>
public sealed class InboxMessage
{
    public InboxMessage(Guid messageId, string consumer, DateTimeOffset processedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consumer);

        MessageId = messageId;
        Consumer = consumer;
        ProcessedAt = processedAt;
    }

    public Guid MessageId { get; private init; }

    public string Consumer { get; private init; }

    public DateTimeOffset ProcessedAt { get; private init; }
}
