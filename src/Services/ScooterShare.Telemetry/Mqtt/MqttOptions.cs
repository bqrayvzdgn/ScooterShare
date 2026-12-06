using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Telemetry.Mqtt;

/// <summary>Broker connection; bound from <c>Mqtt</c> and validated at startup.</summary>
internal sealed class MqttOptions
{
    public const string SectionName = "Mqtt";

    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; } = 1883;

    /// <summary>The Dynamic Security admin created by the broker from <c>MOSQUITTO_DYNSEC_PASSWORD</c>.</summary>
    [Required]
    public string AdminUsername { get; set; } = string.Empty;

    /// <summary>Mosquitto refuses to create the admin with a password shorter than 12 characters.</summary>
    [Required]
    [MinLength(12)]
    public string AdminPassword { get; set; } = string.Empty;

    /// <summary>Username of the Telemetry service's own (non-admin) client, used for ingestion from step 2.3.</summary>
    [Required]
    public string ServiceUsername { get; set; } = string.Empty;

    [Required]
    [MinLength(12)]
    public string ServicePassword { get; set; } = string.Empty;

    /// <summary>
    /// Client ID of the ingestion connection. It must stay the same across restarts: the broker keeps the persistent
    /// session (and the messages queued while the service was down) under this ID. Each replica needs its own.
    /// </summary>
    [Required]
    public string IngestClientId { get; set; } = "telemetry-ingest-1";

    /// <summary>How long the broker keeps the ingestion session (and queues device messages) while Telemetry is down.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "1.00:00:00")]
    public TimeSpan IngestSessionExpiry { get; set; } = TimeSpan.FromHours(1);

    /// <summary>How long to wait for the broker to answer one admin command.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:01:00")]
    public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Pause between attempts while the broker is unreachable.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:01:00")]
    public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(2);
}
