namespace ScooterShare.BuildingBlocks.Contracts;

/// <summary>
/// A fact published by one module/service for others, always through the Outbox.
/// Names are past tense (<c>TripStarted</c>). Schemas only grow: removing or renaming a field
/// means a new version (<c>TripEndedV2</c>).
/// </summary>
public interface IIntegrationEvent
{
    /// <summary>UUIDv7; also the de-duplication key for consumer Inboxes.</summary>
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }

    int Version { get; }
}
