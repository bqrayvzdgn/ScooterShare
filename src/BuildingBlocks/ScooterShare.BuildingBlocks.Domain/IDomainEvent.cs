namespace ScooterShare.BuildingBlocks.Domain;

/// <summary>
/// Something that happened inside an aggregate. Domain events stay inside the module; the
/// SaveChanges interceptor translates the relevant ones into integration events in the Outbox.
/// </summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
