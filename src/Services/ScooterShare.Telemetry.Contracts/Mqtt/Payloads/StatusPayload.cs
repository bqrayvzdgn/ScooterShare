namespace ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

/// <summary>
/// <c>v1/scooters/{id}/status</c>, always <b>retained</b>: the broker keeps the last value and hands it to every new
/// subscriber, so anyone can ask "is this scooter online right now?" without waiting for the next message.
/// </summary>
/// <remarks>
/// The device publishes <c>online: true</c> after connecting. It registers <c>online: false</c> as its MQTT
/// <b>Last Will</b> when it connects: if the connection dies without a clean goodbye, the broker publishes the will
/// on the device's behalf (§9.4).
/// </remarks>
public sealed record StatusPayload
{
    public required int V { get; init; }

    public required bool Online { get; init; }
}
