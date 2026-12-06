using System.Buffers;
using System.Text.Json;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>A telemetry message that passed validation.</summary>
internal sealed record IngestedTelemetry(Guid VehicleId, TelemetryPayload Payload, DateTimeOffset ReceivedAt);

/// <summary>
/// Checks one <c>v1/scooters/{id}/telemetry</c> message (CLAUDE.md: every message is validated; an invalid one is
/// logged and counted, it never stops the pipeline). Returns the reason as a short metric tag, or null if valid.
/// </summary>
internal static class TelemetryMessageValidator
{
    public const string InvalidTopic = "topic";
    public const string InvalidJson = "json";
    public const string UnknownVersion = "version";
    public const string OutOfRange = "range";

    private const int MaxHeading = 359;
    private const double MaxSpeedKph = 100;

    public static string? Validate(string topic, ReadOnlySequence<byte> payload, DateTimeOffset receivedAt, out IngestedTelemetry? message)
    {
        message = null;
        if (!TryParseVehicleId(topic, out var vehicleId))
        {
            return InvalidTopic;
        }

        TelemetryPayload? parsed;
        try
        {
            parsed = payload.IsSingleSegment
                ? MqttPayloads.Deserialize<TelemetryPayload>(payload.FirstSpan)
                : MqttPayloads.Deserialize<TelemetryPayload>(payload.ToArray());
        }
        catch (JsonException)
        {
            return InvalidJson; // also missing required fields
        }

        if (parsed is null)
        {
            return InvalidJson;
        }

        if (parsed.V != MqttPayloads.CurrentVersion)
        {
            return UnknownVersion;
        }

        if (!IsInRange(parsed))
        {
            return OutOfRange;
        }

        message = new IngestedTelemetry(vehicleId, parsed, receivedAt);
        return null;
    }

    /// <summary>
    /// The vehicle comes from the topic, not the payload: the broker's ACL already guarantees a device can only
    /// publish under its own ID (K21), so the topic is the trustworthy source.
    /// </summary>
    public static bool TryParseVehicleId(string topic, out Guid vehicleId)
    {
        vehicleId = Guid.Empty;
        var prefix = MqttTopics.Root + "/";
        if (string.IsNullOrEmpty(topic) || !topic.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = topic.AsSpan(prefix.Length);
        var slash = rest.IndexOf('/');
        return slash > 0 && Guid.TryParseExact(rest[..slash], "D", out vehicleId);
    }

    private static bool IsInRange(TelemetryPayload p) =>
        p.Epoch >= 0
        && p.Seq >= 0
        && p.Ts != default
        && GeoPoint.IsValid(p.Lat, p.Lon)
        && double.IsFinite(p.AccM) && p.AccM >= 0
        && double.IsFinite(p.SpeedKph) && p.SpeedKph is >= 0 and <= MaxSpeedKph
        && p.BatteryPct is >= 0 and <= 100
        && p.Heading is null or (>= 0 and <= MaxHeading);
}
