using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ScooterShare.Telemetry;

/// <summary>The service's <c>ActivitySource</c> and <c>Meter</c> (CLAUDE.md: one of each, named <c>ScooterShare.&lt;Service&gt;</c>).</summary>
internal static class TelemetryService
{
    public const string Name = "ScooterShare.Telemetry";

    public static readonly ActivitySource ActivitySource = new(Name);

    private static readonly Meter Meter = new(Name);

    public static readonly Counter<long> DevicesProvisioned = Meter.CreateCounter<long>(
        "telemetry.devices.provisioned", unit: "{device}", description: "Devices given MQTT credentials on the broker.");

    /// <summary>A rise means the broker rejected or did not answer an admin command; provisioning is retried.</summary>
    public static readonly Counter<long> BrokerCommandFailures = Meter.CreateCounter<long>(
        "telemetry.broker.command_failures", unit: "{command}", description: "Dynamic Security commands that failed or timed out.");

    public static readonly Counter<long> MessagesReceived = Meter.CreateCounter<long>(
        "telemetry.mqtt.messages", unit: "{message}", description: "Device messages received from the broker.");

    /// <summary>Tagged with <c>reason</c>: topic, json, version or range.</summary>
    public static readonly Counter<long> InvalidMessages = Meter.CreateCounter<long>(
        "telemetry.mqtt.invalid", unit: "{message}", description: "Device messages dropped by validation.");

    /// <summary>Redeliveries absorbed by the history table's primary key (§9.5, layer 2).</summary>
    public static readonly Counter<long> Duplicates = Meter.CreateCounter<long>(
        "telemetry.mqtt.duplicates", unit: "{message}", description: "Telemetry messages that were already stored.");

    public static readonly Counter<long> PointsStored = Meter.CreateCounter<long>(
        "telemetry.points.stored", unit: "{point}", description: "New rows in telemetry_points.");

    /// <summary>A rise means PostgreSQL is unavailable; the batch is retried and its messages stay unacknowledged.</summary>
    public static readonly Counter<long> BatchFailures = Meter.CreateCounter<long>(
        "telemetry.ingestion.batch_failures", unit: "{batch}", description: "Telemetry batches whose write failed and was retried.");

    /// <summary>Tagged with <c>resend</c> (true for the 2nd and later attempt of the same command).</summary>
    public static readonly Counter<long> CommandsSent = Meter.CreateCounter<long>(
        "telemetry.commands.sent", unit: "{command}", description: "Command publishes to devices, first attempts and resends.");

    public static readonly Counter<long> CommandsExpired = Meter.CreateCounter<long>(
        "telemetry.commands.expired", unit: "{command}", description: "Commands that got no answer before their deadline.");

    /// <summary>Tagged with <c>outcome</c>: Recorded, Duplicate, Invalid, UnknownCommand or VehicleMismatch.</summary>
    public static readonly Counter<long> CommandAcks = Meter.CreateCounter<long>(
        "telemetry.commands.acks", unit: "{message}", description: "Command answers received from devices.");

    /// <summary>Tagged with <c>reason</c>.</summary>
    public static readonly Counter<long> CommandsRefused = Meter.CreateCounter<long>(
        "telemetry.commands.refused", unit: "{command}", description: "Command requests that were not accepted.");
}
