using System.ComponentModel.DataAnnotations;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging;

/// <summary>Retry policy for every consumer endpoint; bound from <c>Messaging:ConsumerRetry</c>.</summary>
public sealed class ConsumerRetryOptions
{
    public const string SectionName = "Messaging:ConsumerRetry";

    [Range(0, 10)]
    public int RetryLimit { get; set; }

    [Range(typeof(TimeSpan), "00:00:00", "00:01:00")]
    public TimeSpan InitialInterval { get; set; }

    [Range(typeof(TimeSpan), "00:00:00", "00:01:00")]
    public TimeSpan IntervalIncrement { get; set; }
}
