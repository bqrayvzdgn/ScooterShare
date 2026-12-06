using ScooterShare.Telemetry.Contracts.Mqtt;

namespace ScooterShare.Telemetry.Provisioning;

/// <summary>One Dynamic Security ACL entry. Type names are the plugin's own (<c>publishClientSend</c>, ...).</summary>
internal sealed record BrokerAcl(string AclType, string Topic, bool Allow = true, int Priority = 0);

/// <param name="AllowWildcardSubscriptions">False stops a client from subscribing to <c>#</c> or <c>+</c> filters at all.</param>
internal sealed record BrokerRole(string Name, string Description, bool AllowWildcardSubscriptions, IReadOnlyList<BrokerAcl> Acls);

/// <summary>
/// Who may do what on the broker (ARCHITECTURE.md §11). Everything not allowed here is denied: the plugin's default
/// is "no publish, no subscribe".
/// </summary>
/// <remarks>
/// <c>%u</c> is replaced by the connecting client's username, which for a scooter is its vehicle ID. So one shared
/// <c>device</c> role is enough to keep every scooter inside its own <c>v1/scooters/{id}/...</c> subtree: scooter A
/// publishing to scooter B's topic gets a PUBACK with reason code <c>NotAuthorized</c>, and the message is dropped.
/// </remarks>
internal static class BrokerAccessPolicy
{
    public const string DeviceRole = "device";
    public const string TelemetryServiceRole = "telemetry-service";

    /// <summary>The <c>$share/telemetry/...</c> group lets several Telemetry replicas split the device traffic (§11).</summary>
    public const string SharedSubscriptionGroup = "telemetry";

    public static readonly BrokerRole Device = new(
        DeviceRole,
        "A scooter: publishes only to its own topics and receives only its own commands.",
        AllowWildcardSubscriptions: false,
        [
            .. MqttTopics.DeviceToCloud.Select(suffix => new BrokerAcl("publishClientSend", $"{MqttTopics.Root}/%u/{suffix}")),
            new BrokerAcl("subscribePattern", $"{MqttTopics.Root}/%u/{MqttTopics.Commands}"),
            new BrokerAcl("publishClientReceive", $"{MqttTopics.Root}/%u/{MqttTopics.Commands}"),
        ]);

    public static readonly BrokerRole TelemetryServiceAccess = new(
        TelemetryServiceRole,
        "The Telemetry service: reads every device topic and sends commands to any device.",
        AllowWildcardSubscriptions: true,
        [
            .. MqttTopics.DeviceToCloud.SelectMany(suffix => new[]
            {
                // Dynamic Security matches a shared subscription against the whole filter, "$share/<group>/" included,
                // so only the shared form is allowed: every replica must join the group to split the traffic.
                new BrokerAcl("subscribePattern", $"$share/{SharedSubscriptionGroup}/{MqttTopics.Root}/+/{suffix}"),
                new BrokerAcl("publishClientReceive", $"{MqttTopics.Root}/+/{suffix}"),
            }),
            new BrokerAcl("publishClientSend", $"{MqttTopics.Root}/+/{MqttTopics.Commands}"),
        ]);

    public static IReadOnlyList<BrokerRole> All { get; } = [Device, TelemetryServiceAccess];
}
