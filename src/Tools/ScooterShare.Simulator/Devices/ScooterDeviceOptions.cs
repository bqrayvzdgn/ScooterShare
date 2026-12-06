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
}
