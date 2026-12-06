using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Telemetry.Commands;
using ScooterShare.Telemetry.Contracts.Commands;

namespace ScooterShare.Telemetry.Infrastructure;

internal sealed class DeviceCommandAcknowledgedMapper : DomainEventMapper<DeviceCommandAcknowledgedDomainEvent>
{
    protected override IIntegrationEvent Map(DeviceCommandAcknowledgedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var command = domainEvent.Command;
        return new DeviceCommandAcknowledged
        {
            CommandId = command.CommandId,
            VehicleId = command.VehicleId,
            Type = command.Type,
            Result = command.Result!,
            Reason = command.Reason,
            DeviceTs = domainEvent.DeviceTs,
            AfterExpiry = domainEvent.AfterExpiry,
            CorrelationId = command.CorrelationId,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

internal sealed class DeviceCommandExpiredMapper : DomainEventMapper<DeviceCommandExpiredDomainEvent>
{
    protected override IIntegrationEvent Map(DeviceCommandExpiredDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var command = domainEvent.Command;
        return new DeviceCommandExpired
        {
            CommandId = command.CommandId,
            VehicleId = command.VehicleId,
            Type = command.Type,
            Attempts = command.Attempts,
            CorrelationId = command.CorrelationId,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
