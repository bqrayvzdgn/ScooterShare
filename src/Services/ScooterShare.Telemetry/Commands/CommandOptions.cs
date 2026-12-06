using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Telemetry.Commands;

/// <summary>Section <c>Telemetry:Commands</c>: the command gateway's timing (ARCHITECTURE.md §9.2).</summary>
internal sealed class CommandOptions
{
    public const string SectionName = "Telemetry:Commands";

    /// <summary>Wait for an answer this long before publishing the same command again.</summary>
    [Range(typeof(TimeSpan), "00:00:00.050", "00:01:00")]
    public TimeSpan ResendInterval { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Resends after the first publish (§9.2: at most 3).</summary>
    [Range(0, 20)]
    public int MaxResends { get; set; } = 3;

    /// <summary>How often the dispatcher looks for commands to publish, resend or expire.</summary>
    [Range(typeof(TimeSpan), "00:00:00.010", "00:00:10")]
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Most commands one dispatcher pass locks and handles.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 100;

    /// <summary>
    /// Client ID of the command connection (publishes commands, receives acks). Fixed across restarts so the broker
    /// keeps acks queued in the persistent session; each replica needs its own.
    /// </summary>
    [Required]
    public string ClientId { get; set; } = "telemetry-commands-1";

    public ResendPolicy ResendPolicy => new(ResendInterval, MaxResends);
}
