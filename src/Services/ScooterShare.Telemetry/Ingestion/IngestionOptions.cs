using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>Section <c>Telemetry:Ingestion</c>: batching and the throttle for <c>VehiclePositionChanged</c> (§7.1).</summary>
internal sealed class IngestionOptions
{
    public const string SectionName = "Telemetry:Ingestion";

    /// <summary>Most messages written in one database transaction.</summary>
    [Range(1, 10_000)]
    public int BatchSize { get; set; } = 500;

    /// <summary>
    /// Messages waiting for the writer. When full, the MQTT receive loop waits, which slows the broker down instead
    /// of running out of memory.
    /// </summary>
    [Range(1, 1_000_000)]
    public int QueueCapacity { get; set; } = 10_000;

    /// <summary>Pause before writing a failed batch again (database down, conflict).</summary>
    [Range(typeof(TimeSpan), "00:00:00.050", "00:01:00")]
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>On a trip, publish the position at most this often.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:10:00")]
    public TimeSpan TripPublishInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>While parked, publish only after the scooter moved farther than this (GPS jitter stays below it).</summary>
    [Range(0.0, 1000.0)]
    public double ParkedMoveThresholdM { get; set; } = 25;
}
