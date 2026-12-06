using System.ComponentModel.DataAnnotations;
using ScooterShare.Telemetry.Contracts.Devices;

namespace ScooterShare.Telemetry.Provisioning;

/// <summary>Bound from <c>Devices</c> and validated at startup.</summary>
internal sealed class DeviceProvisioningOptions
{
    public const string SectionName = "Devices";

    /// <summary>Key from which every device password is derived (K21). The simulator must use the same value.</summary>
    [Required]
    [MinLength(DeviceCredentials.MinSecretLength)]
    public string ProvisioningSecret { get; set; } = string.Empty;
}
