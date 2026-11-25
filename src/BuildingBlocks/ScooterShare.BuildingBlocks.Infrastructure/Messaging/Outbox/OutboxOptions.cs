using System.ComponentModel.DataAnnotations;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>Outbox processor tuning; bound from <c>Messaging:Outbox</c> and validated at startup.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Messaging:Outbox";

    /// <summary>How long the processor sleeps when the Outbox is empty.</summary>
    [Range(typeof(TimeSpan), "00:00:00.010", "00:01:00")]
    public TimeSpan PollingInterval { get; set; }

    /// <summary>Messages locked and published per transaction.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; }

    /// <summary>After this many failed publish attempts a message is left for manual inspection.</summary>
    [Range(1, 100)]
    public int MaxAttempts { get; set; }
}
