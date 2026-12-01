using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure;

/// <summary>Turns the module-internal domain event into the public <see cref="VehicleRegistered"/> event.</summary>
internal sealed class VehicleRegisteredMapper : DomainEventMapper<VehicleRegisteredDomainEvent>
{
    protected override IIntegrationEvent Map(VehicleRegisteredDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new VehicleRegistered
        {
            VehicleId = domainEvent.VehicleId.Value,
            VehicleTypeId = domainEvent.VehicleTypeId.Value,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
