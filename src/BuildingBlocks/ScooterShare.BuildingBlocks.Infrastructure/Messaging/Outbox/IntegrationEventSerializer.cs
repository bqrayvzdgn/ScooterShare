using System.Text.Json;
using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>Converts integration events to and from the Outbox <c>(type, payload)</c> columns.</summary>
public static class IntegrationEventSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary><c>Namespace.Type, Assembly</c> — no assembly version, so a redeploy can still read old rows.</summary>
    public static string TypeName(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return $"{eventType.FullName}, {eventType.Assembly.GetName().Name}";
    }

    public static OutboxMessage ToOutboxMessage(IIntegrationEvent integrationEvent, string? traceParent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var type = integrationEvent.GetType();
        return new OutboxMessage(
            integrationEvent.EventId,
            TypeName(type),
            JsonSerializer.Serialize(integrationEvent, type, Options),
            integrationEvent.OccurredAt,
            traceParent);
    }

    public static (IIntegrationEvent Event, Type Type) Deserialize(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var type = System.Type.GetType(message.Type, throwOnError: true)!;
        var integrationEvent = JsonSerializer.Deserialize(message.Payload, type, Options) as IIntegrationEvent
            ?? throw new InvalidOperationException($"Outbox message {message.Id} is not an {nameof(IIntegrationEvent)}.");
        return (integrationEvent, type);
    }
}
