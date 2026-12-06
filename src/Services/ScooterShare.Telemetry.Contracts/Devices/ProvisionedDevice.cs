namespace ScooterShare.Telemetry.Contracts.Devices;

/// <summary>Response of Telemetry's <c>GET /devices</c>: every scooter that has a broker user.</summary>
/// <remarks>
/// No secret travels here: a device password can only be derived with the provisioning secret (K21). The simulator
/// uses this list to know which scooters to play (K23).
/// </remarks>
public sealed record ProvisionedDevicesResponse(IReadOnlyList<ProvisionedDevice> Devices);

public sealed record ProvisionedDevice(Guid VehicleId, string MqttUsername, DateTimeOffset ProvisionedAt);
