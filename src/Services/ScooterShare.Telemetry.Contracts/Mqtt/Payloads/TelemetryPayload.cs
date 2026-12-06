namespace ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

/// <summary>
/// <c>v1/scooters/{id}/telemetry</c>: a periodic position report (ARCHITECTURE.md §11). Every 30 s while parked,
/// every 2 s on a trip.
/// </summary>
/// <remarks>
/// <see cref="Epoch"/> and <see cref="Seq"/> order the device's messages, never <see cref="Ts"/>: the device clock may
/// jump backwards, a boot counter and a per-boot counter cannot (§9.5).
/// </remarks>
public sealed record TelemetryPayload
{
    /// <summary>Payload schema version; a receiver rejects versions it does not know.</summary>
    public required int V { get; init; }

    /// <summary>Boot counter: the device adds one at every start and keeps it across restarts.</summary>
    public required long Epoch { get; init; }

    /// <summary>Message counter within one boot; strictly increasing.</summary>
    public required long Seq { get; init; }

    /// <summary>Device time (UTC) when the position was taken.</summary>
    public required DateTimeOffset Ts { get; init; }

    public required double Lat { get; init; }

    public required double Lon { get; init; }

    /// <summary>GPS accuracy radius in metres (smaller is better).</summary>
    public required double AccM { get; init; }

    public required double SpeedKph { get; init; }

    /// <summary>Direction of travel in degrees (0 = north); absent while standing still.</summary>
    public int? Heading { get; init; }

    public required int BatteryPct { get; init; }

    /// <summary>True while parked; false once a rider has unlocked the scooter.</summary>
    public required bool Locked { get; init; }
}
