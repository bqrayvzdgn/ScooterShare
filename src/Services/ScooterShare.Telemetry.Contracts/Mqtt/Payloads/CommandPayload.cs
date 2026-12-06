namespace ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

/// <summary><c>v1/scooters/{id}/commands</c> (cloud → device), ARCHITECTURE.md §11.</summary>
/// <remarks>
/// A resend carries the same <see cref="CommandId"/>; the device runs a command at most once and repeats its earlier
/// answer for a copy (§9.2.2). The W3C <c>traceparent</c> travels as an MQTT 5 user property, not in the JSON.
/// </remarks>
public sealed record CommandPayload
{
    public required int V { get; init; }

    public required Guid CommandId { get; init; }

    /// <summary>One of <c>DeviceCommandTypes</c>.</summary>
    public required string Type { get; init; }

    public CommandArgs Args { get; init; } = new();

    public required DateTimeOffset IssuedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>
    /// Lifetime counted from the moment the device receives the command, for a device whose clock is off: it runs
    /// the command only while both <see cref="ExpiresAt"/> and this window allow it (§9.2 note).
    /// </summary>
    public required int TtlSeconds { get; init; }
}

/// <summary>Command arguments; only the ones the type needs are set.</summary>
public sealed record CommandArgs
{
    /// <summary>For <c>set_speed_limit</c>.</summary>
    public int? MaxKph { get; init; }
}

/// <summary><c>v1/scooters/{id}/commands/ack</c> (device → cloud).</summary>
public sealed record CommandAckPayload
{
    public required int V { get; init; }

    public required long Epoch { get; init; }

    public required long Seq { get; init; }

    public required Guid CommandId { get; init; }

    /// <summary><c>ok</c> or <c>rejected</c>.</summary>
    public required string Result { get; init; }

    public string? Reason { get; init; }

    public required DateTimeOffset Ts { get; init; }
}
