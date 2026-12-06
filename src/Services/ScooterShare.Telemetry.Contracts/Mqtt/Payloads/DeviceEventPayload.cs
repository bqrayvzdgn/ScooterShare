namespace ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

/// <summary><c>v1/scooters/{id}/events</c>: something happened on the device (§11), e.g. <see cref="DeviceEventTypes.Boot"/>.</summary>
public sealed record DeviceEventPayload
{
    public required int V { get; init; }

    public required long Epoch { get; init; }

    public required long Seq { get; init; }

    public required DateTimeOffset Ts { get; init; }

    /// <summary>One of <see cref="DeviceEventTypes"/>.</summary>
    public required string Type { get; init; }
}

/// <summary>The event types a device may send on its <c>events</c> topic (§11).</summary>
public static class DeviceEventTypes
{
    public const string Boot = "boot";
    public const string LockStateChanged = "lock_state_changed";
    public const string BatteryLow = "battery_low";
    public const string TamperAlarm = "tamper_alarm";
}
