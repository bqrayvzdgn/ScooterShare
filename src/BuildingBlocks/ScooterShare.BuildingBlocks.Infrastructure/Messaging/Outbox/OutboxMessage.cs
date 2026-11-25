namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// An integration event waiting to be published. It is written in the same database transaction as
/// the business change that produced it, so either both are stored or neither is (ARCHITECTURE.md §13).
/// </summary>
public sealed class OutboxMessage
{
    public OutboxMessage(Guid id, string type, string payload, DateTimeOffset occurredAt, string? traceParent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);

        Id = id;
        Type = type;
        Payload = payload;
        OccurredAt = occurredAt;
        TraceParent = traceParent;
    }

    /// <summary>Equals the event's <c>EventId</c>; consumers use it as the Inbox de-duplication key.</summary>
    public Guid Id { get; private init; }

    /// <summary>CLR type of the event (<c>Namespace.Type, Assembly</c>), used to deserialize <see cref="Payload"/>.</summary>
    public string Type { get; private init; }

    /// <summary>The event serialized as JSON (<c>jsonb</c> column).</summary>
    public string Payload { get; private init; }

    public DateTimeOffset OccurredAt { get; private init; }

    /// <summary>W3C <c>traceparent</c> of the request that raised the event, so the trace continues after the commit.</summary>
    public string? TraceParent { get; private init; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public void MarkPublished(DateTimeOffset now)
    {
        ProcessedAt = now;
        Attempts++;
        LastError = null;
    }

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error;
    }
}
