using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Just before <c>SaveChanges</c>, drains the domain events of every tracked aggregate, maps the
/// public ones to integration events and adds them to the Outbox. Because the Outbox rows are part of
/// the same <c>SaveChanges</c>, they commit (or roll back) together with the aggregate.
/// </summary>
public sealed class DomainEventsToOutboxInterceptor(IEnumerable<IDomainEventMapper> mappers) : SaveChangesInterceptor
{
    private readonly IDomainEventMapper[] _mappers = mappers.ToArray();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        AddOutboxMessages(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        AddOutboxMessages(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void AddOutboxMessages(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var domainEvents = context.ChangeTracker
            .Entries<IHasDomainEvents>()
            .SelectMany(entry => entry.Entity.DequeueDomainEvents())
            .ToList();

        var traceParent = Activity.Current?.Id;
        foreach (var domainEvent in domainEvents)
        {
            foreach (var mapper in _mappers)
            {
                if (mapper.TryMap(domainEvent) is { } integrationEvent)
                {
                    context.Set<OutboxMessage>().Add(IntegrationEventSerializer.ToOutboxMessage(integrationEvent, traceParent));
                }
            }
        }
    }
}
