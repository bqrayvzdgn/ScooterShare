using System.Globalization;

namespace ScooterShare.Telemetry.Contracts.Mqtt;

/// <summary>
/// The device topic tree from ARCHITECTURE.md §11. Every topic starts with <c>v1/scooters/{vehicleId}</c>, so the
/// broker can restrict a device to its own subtree by matching that level against the MQTT username.
/// </summary>
public static class MqttTopics
{
    public const string Root = "v1/scooters";

    /// <summary>Device → cloud topics, relative to <c>v1/scooters/{id}/</c>.</summary>
    public static readonly IReadOnlyList<string> DeviceToCloud = ["telemetry", "telemetry/batch", "events", "status", "commands/ack"];

    /// <summary>Cloud → device topic, relative to <c>v1/scooters/{id}/</c>.</summary>
    public const string Commands = "commands";

    public static string Telemetry(Guid vehicleId) => For(vehicleId, "telemetry");

    public static string Status(Guid vehicleId) => For(vehicleId, "status");

    public static string Events(Guid vehicleId) => For(vehicleId, "events");

    public static string CommandsFor(Guid vehicleId) => For(vehicleId, Commands);

    /// <summary>Device → cloud answer to a command.</summary>
    public const string CommandAck = "commands/ack";

    public static string CommandAckFor(Guid vehicleId) => For(vehicleId, CommandAck);

    /// <summary><c>v1/scooters/{vehicleId}/{suffix}</c>.</summary>
    public static string For(Guid vehicleId, string suffix) =>
        string.Create(CultureInfo.InvariantCulture, $"{Root}/{vehicleId:D}/{suffix}");
}
