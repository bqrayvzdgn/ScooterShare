using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Telemetry.Contracts.Commands;

/// <summary>
/// "Send this command to that scooter" (ARCHITECTURE.md §7.1, §9.2). The monolith never talks MQTT; Rentals
/// (unlock/lock) and Zones (speed limit) publish this and Telemetry's command gateway delivers it.
/// </summary>
/// <remarks>
/// Imperative in meaning but a message in form: it travels through the sender's Outbox like any event. The sender
/// creates <see cref="CommandId"/> and keeps it to match the answer (<see cref="DeviceCommandAcknowledged"/> or
/// <see cref="DeviceCommandExpired"/>). Sending the same <see cref="CommandId"/> twice delivers the command once.
/// </remarks>
public sealed record DeviceCommandRequested : IntegrationEvent
{
    public required Guid CommandId { get; init; }

    public required Guid VehicleId { get; init; }

    /// <summary>One of <see cref="DeviceCommandTypes"/>.</summary>
    public required string Type { get; init; }

    /// <summary>Only for <see cref="DeviceCommandTypes.SetSpeedLimit"/>.</summary>
    public int? MaxKph { get; init; }

    /// <summary>After this moment the command must not run any more; Telemetry then publishes <see cref="DeviceCommandExpired"/>.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>The sender's business ID (e.g. the rental), echoed in the answer.</summary>
    public Guid? CorrelationId { get; init; }
}

/// <summary>The scooter answered a command. Published once per command, even if the answer arrives late or twice.</summary>
public sealed record DeviceCommandAcknowledged : IntegrationEvent
{
    public required Guid CommandId { get; init; }

    public required Guid VehicleId { get; init; }

    public required string Type { get; init; }

    /// <summary><see cref="DeviceCommandResults.Ok"/> or <see cref="DeviceCommandResults.Rejected"/>.</summary>
    public required string Result { get; init; }

    /// <summary>Why it was rejected, e.g. <see cref="DeviceCommandRejections.Expired"/>; null when ok.</summary>
    public string? Reason { get; init; }

    /// <summary>The device's time of the answer.</summary>
    public required DateTimeOffset DeviceTs { get; init; }

    /// <summary>True when the answer came after <see cref="DeviceCommandExpired"/> was already published (§9.2.6: compensate).</summary>
    public required bool AfterExpiry { get; init; }

    public Guid? CorrelationId { get; init; }
}

/// <summary>No answer from the scooter before <c>ExpiresAt</c>; Telemetry stopped resending.</summary>
public sealed record DeviceCommandExpired : IntegrationEvent
{
    public required Guid CommandId { get; init; }

    public required Guid VehicleId { get; init; }

    public required string Type { get; init; }

    /// <summary>How many times the command was published to the scooter (0 if it never got out).</summary>
    public required int Attempts { get; init; }

    public Guid? CorrelationId { get; init; }
}
