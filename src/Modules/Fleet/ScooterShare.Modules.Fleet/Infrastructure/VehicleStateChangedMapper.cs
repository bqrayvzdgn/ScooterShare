using System.Text.Json;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure;

/// <summary>
/// Turns the module-internal domain event into the public <see cref="VehicleStateChanged"/>. The enums become
/// the same snake_case strings the database stores (<see cref="BuildingBlocks.Infrastructure.Persistence.SnakeCaseEnumConverter{TEnum}"/>).
/// </summary>
internal sealed class VehicleStateChangedMapper : DomainEventMapper<VehicleStateChangedDomainEvent>
{
    protected override IIntegrationEvent Map(VehicleStateChangedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new VehicleStateChanged
        {
            VehicleId = domainEvent.VehicleId.Value,
            From = ToMdsName(domainEvent.From),
            To = ToMdsName(domainEvent.To),
            EventType = ToMdsName(domainEvent.EventType),
            At = domainEvent.OccurredAt,
            OccurredAt = domainEvent.OccurredAt,
        };
    }

    private static string ToMdsName<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
}
