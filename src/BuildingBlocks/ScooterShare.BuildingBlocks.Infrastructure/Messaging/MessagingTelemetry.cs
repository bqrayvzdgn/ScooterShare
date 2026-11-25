using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging;

/// <summary>
/// OpenTelemetry sources for the Outbox/Inbox. Hosts must register <see cref="Name"/> with
/// <c>AddScooterShareObservability</c> for these spans and metrics to be exported.
/// </summary>
public static class MessagingTelemetry
{
    public const string Name = "ScooterShare.Messaging";

    public static readonly ActivitySource ActivitySource = new(Name);

    private static readonly Meter Meter = new(Name);

    public static readonly Counter<long> Published = Meter.CreateCounter<long>(
        "outbox.published", unit: "{message}", description: "Outbox messages published to the broker.");

    public static readonly Counter<long> PublishFailed = Meter.CreateCounter<long>(
        "outbox.publish_failed", unit: "{message}", description: "Failed publish attempts.");

    public static readonly Histogram<double> PublishLatency = Meter.CreateHistogram<double>(
        "outbox.publish_latency", unit: "ms", description: "Time from the event occurring to it being published.");

    public static readonly Counter<long> DuplicatesSkipped = Meter.CreateCounter<long>(
        "inbox.duplicates_skipped", unit: "{message}", description: "Redelivered messages ignored by the Inbox.");
}
