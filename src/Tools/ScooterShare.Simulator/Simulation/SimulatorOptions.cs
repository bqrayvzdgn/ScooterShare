using System.ComponentModel.DataAnnotations;
using ScooterShare.Telemetry.Contracts.Devices;

namespace ScooterShare.Simulator.Simulation;

/// <summary>Section <c>Simulator</c>: which scooters to play and where they stand.</summary>
internal sealed class SimulatorOptions
{
    public const string SectionName = "Simulator";

    /// <summary>Telemetry's base address; <c>GET /devices</c> lists the scooters to play (K23).</summary>
    [Required]
    public Uri? TelemetryBaseUrl { get; set; }

    /// <summary>The same secret Telemetry uses: a device derives its own MQTT password from it (K21).</summary>
    [Required]
    [MinLength(DeviceCredentials.MinSecretLength)]
    public string ProvisioningSecret { get; set; } = string.Empty;

    [Range(1, 1000)]
    public int MaxDevices { get; set; } = 50;

    /// <summary>How often to look for newly provisioned scooters.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan DiscoveryInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Folder for each scooter's persisted <see cref="Devices.DeviceState"/> (a volume in Docker).</summary>
    [Required]
    public string StateDirectory { get; set; } = "simulator-state";

    /// <summary>New scooters start at a random spot within <see cref="SpreadM"/> of this point (default: Kadıköy).</summary>
    [Range(-90.0, 90.0)]
    public double CenterLat { get; set; } = 40.9903;

    [Range(-180.0, 180.0)]
    public double CenterLon { get; set; } = 29.0290;

    [Range(1, 50_000)]
    public int SpreadM { get; set; } = 1500;
}
