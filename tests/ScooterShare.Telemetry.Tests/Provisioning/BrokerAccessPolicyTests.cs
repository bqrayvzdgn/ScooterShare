using ScooterShare.Telemetry.Provisioning;

namespace ScooterShare.Telemetry.Tests.Provisioning;

[Trait("Category", "Unit")]
public sealed class BrokerAccessPolicyTests
{
    [Fact]
    public void Device_EveryAllowedTopic_IsInsideTheDevicesOwnSubtree()
    {
        // Assert: a topic without the %u level would let a scooter touch other scooters' topics
        BrokerAccessPolicy.Device.Acls.ShouldAllBe(acl => acl.Topic.StartsWith("v1/scooters/%u/", StringComparison.Ordinal));
    }

    [Fact]
    public void Device_WildcardSubscriptions_AreNotAllowed()
    {
        BrokerAccessPolicy.Device.AllowWildcardSubscriptions.ShouldBeFalse();
    }

    [Fact]
    public void Device_PublishTopics_MatchArchitectureSection11()
    {
        // Act
        var published = BrokerAccessPolicy.Device.Acls
            .Where(acl => acl.AclType == "publishClientSend")
            .Select(acl => acl.Topic);

        // Assert
        published.ShouldBe(
        [
            "v1/scooters/%u/telemetry",
            "v1/scooters/%u/telemetry/batch",
            "v1/scooters/%u/events",
            "v1/scooters/%u/status",
            "v1/scooters/%u/commands/ack",
        ], ignoreOrder: true);
    }

    [Fact]
    public void Device_SubscribeTopics_AreOnlyItsOwnCommands()
    {
        BrokerAccessPolicy.Device.Acls
            .Where(acl => acl.AclType == "subscribePattern")
            .Select(acl => acl.Topic)
            .ShouldHaveSingleItem()
            .ShouldBe("v1/scooters/%u/commands");
    }
}
