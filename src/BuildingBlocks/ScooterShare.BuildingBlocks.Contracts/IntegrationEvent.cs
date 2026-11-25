namespace ScooterShare.BuildingBlocks.Contracts;

/// <summary>Convenience base for integration events; concrete events are <c>sealed record</c>s.</summary>
public abstract record IntegrationEvent : IIntegrationEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public required DateTimeOffset OccurredAt { get; init; }

    public virtual int Version { get; init; } = 1;
}
