using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Translates a domain event (internal to a module) into the integration event other modules see.
/// Domain events without a mapper stay inside the module.
/// </summary>
public interface IDomainEventMapper
{
    /// <summary>Returns the integration event for <paramref name="domainEvent"/>, or <c>null</c> if this mapper does not handle it.</summary>
    IIntegrationEvent? TryMap(IDomainEvent domainEvent);
}

/// <summary>Typed convenience base: one mapper per domain event type.</summary>
public abstract class DomainEventMapper<TDomainEvent> : IDomainEventMapper
    where TDomainEvent : IDomainEvent
{
    public IIntegrationEvent? TryMap(IDomainEvent domainEvent) =>
        domainEvent is TDomainEvent typed ? Map(typed) : null;

    protected abstract IIntegrationEvent Map(TDomainEvent domainEvent);
}
