using ScooterShare.Telemetry.Contracts.Devices;

namespace ScooterShare.Telemetry.Devices;

/// <summary>
/// A scooter's connection identity on the Telemetry side. The password is not stored: it is derived from the
/// vehicle ID (K21) and the broker keeps its own salted hash. Sequence tracking (<c>last_epoch</c>, <c>last_seq</c>)
/// joins in step 2.4.
/// </summary>
internal sealed class Device
{
    /// <summary>Also the width of the database column; a canonical GUID string is 36 characters.</summary>
    public const int MaxUsernameLength = 64;

    private Device(Guid vehicleId, string mqttUsername, DateTimeOffset registeredAt, DateTimeOffset provisionedAt)
    {
        VehicleId = vehicleId;
        MqttUsername = mqttUsername;
        RegisteredAt = registeredAt;
        ProvisionedAt = provisionedAt;
    }

    public Guid VehicleId { get; private set; }

    public string MqttUsername { get; private set; }

    /// <summary>When Fleet registered the vehicle (the event's <c>OccurredAt</c>).</summary>
    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>When the broker last accepted this device's credentials.</summary>
    public DateTimeOffset ProvisionedAt { get; private set; }

    public static Device Provisioned(Guid vehicleId, DateTimeOffset registeredAt, DateTimeOffset provisionedAt) =>
        new(vehicleId, DeviceCredentials.Username(vehicleId), registeredAt, provisionedAt);

    public void MarkProvisioned(DateTimeOffset provisionedAt) => ProvisionedAt = provisionedAt;
}
