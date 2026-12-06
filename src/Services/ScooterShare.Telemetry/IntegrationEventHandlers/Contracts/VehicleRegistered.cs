using MassTransit;
using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Telemetry.IntegrationEventHandlers.Contracts;

/// <summary>
/// Telemetry's own copy of Fleet's <c>VehicleRegistered</c> (only the fields it reads).
/// </summary>
/// <remarks>
/// Telemetry is a separate service and may not reference any monolith project, Fleet.Contracts included (CLAUDE.md).
/// MassTransit does not care about the CLR type, only about two names: the RabbitMQ exchange a message is published
/// to (<c>[EntityName]</c>) and the message type URN in the envelope that picks the consumer (<c>[MessageUrn]</c>).
/// This copy carries Fleet's values for both, so it is bound to Fleet's exchange and accepts Fleet's messages.
/// Fleet's event only ever gains fields (no renames), so the copy stays compatible; a breaking change would arrive as
/// <c>VehicleRegisteredV2</c> (ARCHITECTURE.md K22).
/// <para>
/// It must be <b>public</b>, unlike the rest of the service. MassTransit treats a non-public message type as temporary
/// and declares its exchange as non-durable and auto-delete. Fleet declares the same exchange as durable, RabbitMQ
/// rejects the mismatch, and every publish of the event then hangs, Fleet's Outbox included.
/// </para>
/// </remarks>
[EntityName(FleetMessageName)]
[MessageUrn(FleetMessageName)]
public sealed record VehicleRegistered : IntegrationEvent
{
    /// <summary>MassTransit's default name for <c>ScooterShare.Modules.Fleet.Contracts.VehicleRegistered</c>.</summary>
    public const string FleetMessageName = "ScooterShare.Modules.Fleet.Contracts:VehicleRegistered";

    public required Guid VehicleId { get; init; }
}
