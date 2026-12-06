using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

/// <summary>
/// One JSON shape for every MQTT payload, shared by the devices (simulator) and the Telemetry service so the two can
/// never disagree on field names.
/// </summary>
public static class MqttPayloads
{
    /// <summary>The payload schema version this code writes and understands (<c>"v": 1</c>).</summary>
    public const int CurrentVersion = 1;

    /// <summary>camelCase names as in ARCHITECTURE.md §11 (<c>accM</c>, <c>batteryPct</c>); null fields are left out.</summary>
    public static JsonSerializerOptions JsonOptions => MqttJsonContext.Default.Options;

    public static byte[] Serialize<T>(T payload) => JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);

    /// <exception cref="JsonException">The bytes are not valid JSON for <typeparamref name="T"/>.</exception>
    public static T? Deserialize<T>(ReadOnlySpan<byte> utf8Json) => JsonSerializer.Deserialize<T>(utf8Json, JsonOptions);

    /// <summary>The MQTT 5 user property that carries the W3C trace context of a command and its ack (§11).</summary>
    public const string TraceParentProperty = "traceparent";
}

/// <summary>
/// Compile-time generated (de)serializers for the payloads: no reflection per message, which matters at telemetry rates.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TelemetryPayload))]
[JsonSerializable(typeof(StatusPayload))]
[JsonSerializable(typeof(DeviceEventPayload))]
[JsonSerializable(typeof(CommandPayload))]
[JsonSerializable(typeof(CommandAckPayload))]
internal sealed partial class MqttJsonContext : JsonSerializerContext;
