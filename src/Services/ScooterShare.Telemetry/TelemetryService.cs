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
}
