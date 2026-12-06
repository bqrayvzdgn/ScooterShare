using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MQTTnet;
using MQTTnet.Protocol;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Provisioning;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// Step 2.1 "done" criterion: on the real broker, with the real config and roles, a scooter can only use its own
/// topics. Writing to another scooter's topic is refused with the MQTT 5 reason code <c>NotAuthorized</c>.
/// </summary>
[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class MqttAclTests(TelemetryServiceFixture fixture) : IAsyncLifetime
{
    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(10);

    private readonly Guid _vehicleA = Guid.CreateVersion7();
    private readonly Guid _vehicleB = Guid.CreateVersion7();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        // Give two scooters broker users the same way the VehicleRegistered consumer does.
        var brokerAccess = fixture.Services.GetRequiredService<BrokerAccessManager>();
        foreach (var vehicleId in new[] { _vehicleA, _vehicleB })
        {
            await brokerAccess.EnsureClientAsync(
                DeviceCredentials.Username(vehicleId),
                DeviceCredentials.DerivePassword(TelemetryServiceFixture.ProvisioningSecret, vehicleId),
                "Scooter",
                [BrokerAccessPolicy.DeviceRole],
                Ct);
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Connect_WithoutCredentials_IsRejected()
    {
        // Act
        var result = await TestMqttClients.TryConnectResultAsync(fixture, username: null, password: null, Ct);

        // Assert
        // Mosquitto answers with CONNACK reason code 135 (NotAuthorized) and closes the connection
        result.ShouldBe(MqttClientConnectResultCode.NotAuthorized);
    }

    [Fact]
    public async Task Connect_WithWrongPassword_IsRejected()
    {
        // Act
        var result = await TestMqttClients.TryConnectResultAsync(fixture, DeviceCredentials.Username(_vehicleA), "not-the-derived-password", Ct);

        // Assert
        // Mosquitto answers with CONNACK reason code 135 (NotAuthorized) and closes the connection
        result.ShouldBe(MqttClientConnectResultCode.NotAuthorized);
    }

    [Fact]
    public async Task Publish_ToOwnTelemetryTopic_IsDeliveredToTelemetryService()
    {
        // Arrange: the service listens the way ingestion will (shared subscription, step 2.3)
        using var service = await TestMqttClients.ConnectServiceAsync(fixture, Ct);
        var received = new TaskCompletionSource<MqttApplicationMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.ApplicationMessageReceivedAsync += args =>
        {
            if (args.ApplicationMessage.Topic == MqttTopics.Telemetry(_vehicleA))
            {
                received.TrySetResult(args.ApplicationMessage);
            }

            return Task.CompletedTask;
        };
        var subscribed = await service.SubscribeAsync(
            new MqttClientSubscribeOptionsBuilder()
                .WithTopicFilter($"$share/{BrokerAccessPolicy.SharedSubscriptionGroup}/{MqttTopics.Root}/+/telemetry", MqttQualityOfServiceLevel.AtLeastOnce)
                .Build(),
            Ct);
        subscribed.Items.ShouldHaveSingleItem().ResultCode.ShouldBe(MqttClientSubscribeResultCode.GrantedQoS1);

        using var device = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleA, Ct);

        // Act
        var result = await device.PublishAsync(Telemetry(MqttTopics.Telemetry(_vehicleA)), Ct);

        // Assert
        result.ReasonCode.ShouldBe(MqttClientPublishReasonCode.Success);
        var message = await received.Task.WaitAsync(DeliveryTimeout, Ct);
        Encoding.UTF8.GetString(message.Payload).ShouldContain("\"v\":1");
    }

    [Fact]
    public async Task Publish_ToOtherVehicleTopic_ReturnsNotAuthorized()
    {
        // Arrange
        using var deviceA = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleA, Ct);

        // Act: scooter A pretends to be scooter B
        var result = await deviceA.PublishAsync(Telemetry(MqttTopics.Telemetry(_vehicleB)), Ct);

        // Assert: QoS 1 gets a PUBACK, and in MQTT 5 it says why the message was dropped
        result.ReasonCode.ShouldBe(MqttClientPublishReasonCode.NotAuthorized);
    }

    [Fact]
    public async Task Publish_ToOwnCommandsTopic_ReturnsNotAuthorized()
    {
        // Arrange
        using var device = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleA, Ct);

        // Act: only the cloud sends commands; a scooter must not be able to unlock itself
        var result = await device.PublishAsync(Telemetry(MqttTopics.CommandsFor(_vehicleA)), Ct);

        // Assert
        result.ReasonCode.ShouldBe(MqttClientPublishReasonCode.NotAuthorized);
    }

    [Fact]
    public async Task Subscribe_ToOwnCommands_IsGranted()
    {
        // Arrange
        using var device = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleA, Ct);

        // Act
        var result = await device.SubscribeAsync(SubscribeTo(MqttTopics.CommandsFor(_vehicleA)), Ct);

        // Assert
        result.Items.ShouldHaveSingleItem().ResultCode.ShouldBe(MqttClientSubscribeResultCode.GrantedQoS1);
    }

    [Fact]
    public async Task Subscribe_ToOtherVehicleCommands_ReturnsNotAuthorized()
    {
        // Arrange
        using var deviceA = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleA, Ct);

        // Act: scooter A tries to listen to scooter B's unlock commands
        var result = await deviceA.SubscribeAsync(SubscribeTo(MqttTopics.CommandsFor(_vehicleB)), Ct);

        // Assert
        result.Items.ShouldHaveSingleItem().ResultCode.ShouldBe(MqttClientSubscribeResultCode.NotAuthorized);
    }

    [Fact]
    public async Task Subscribe_WithWildcard_ReturnsNotAuthorized()
    {
        // Arrange
        using var device = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleA, Ct);

        // Act: "+" would match every scooter's commands
        var result = await device.SubscribeAsync(SubscribeTo($"{MqttTopics.Root}/+/{MqttTopics.Commands}"), Ct);

        // Assert
        result.Items.ShouldHaveSingleItem().ResultCode.ShouldBe(MqttClientSubscribeResultCode.NotAuthorized);
    }

    private static MqttApplicationMessage Telemetry(string topic) =>
        new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload("""{"v":1,"epoch":1,"seq":1}""")
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();

    private static MqttClientSubscribeOptions SubscribeTo(string topic) =>
        new MqttClientSubscribeOptionsBuilder().WithTopicFilter(topic, MqttQualityOfServiceLevel.AtLeastOnce).Build();
}
