using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Simulator.Devices;

/// <summary>How every simulated scooter talks to the broker (section <c>Simulator:Device</c>).</summary>
public sealed class ScooterDeviceOptions
{
    public const string SectionName = "Simulator:Device";

    [Required]
    public string MqttHost { get; set; } = "localhost";

    [Range(1, 65535)]
    public int MqttPort { get; set; } = 1883;

    /// <summary>
    /// MQTT keep-alive. The broker publishes the Last Will after 1.5 × this period of silence (§9.4: 60 s → 90 s).
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:10:00")]
    public TimeSpan KeepAlive { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Report period while parked (§11: 30 s).</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan ParkedInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Wait before trying again after a failed connect or publish.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:10:00")]
    public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The accuracy radius the simulated GPS reports, in metres.</summary>
    [Range(0.0, 100.0)]
    public double GpsAccuracyM { get; set; } = 5;

    /// <summary>Report period on a trip (§11: 2 s).</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:10:00")]
    public TimeSpan TripInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Riding speed is drawn between these two (km/h), capped by a speed limit command.</summary>
    [Range(1, 45)]
    public int TripMinSpeedKph { get; set; } = 10;

    [Range(1, 45)]
    public int TripMaxSpeedKph { get; set; } = 20;

    /// <summary>
    /// How long the broker keeps the scooter's session while it is offline, so a command sent during a short outage
    /// is delivered on reconnect.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "1.00:00:00")]
    public TimeSpan SessionExpiry { get; set; } = TimeSpan.FromHours(1);

    /// <summary>How many recent command IDs the scooter remembers to recognise a resend.</summary>
    [Range(1, 10_000)]
    public int RememberedCommands { get; set; } = 100;

    /// <summary>Chaos (§9.2 demo): share of command acks never sent, 0–1.</summary>
    [Range(0.0, 1.0)]
    public double AckDropRate { get; set; }

    /// <summary>Chaos: wait this long before sending an ack.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:01:00")]
    public TimeSpan AckDelay { get; set; } = TimeSpan.Zero;
}
