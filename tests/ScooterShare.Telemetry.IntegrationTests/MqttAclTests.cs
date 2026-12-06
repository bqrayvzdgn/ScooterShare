using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MQTTnet;
using MQTTnet.Protocol;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Infrastructure;
using ScooterShare.Telemetry.Provisioning;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// Step 2.1 "done" criterion: on the real broker, with the real config and roles, a scooter can only use its own
/// topics. Writing to another scooter's topic is refused with the MQTT 5 reason code <c>NotAuthorized</c>.
/// </summary>
[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class MqttAclTests(TelemetryServiceFixture fixture) : IAsyncLifetime
{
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
    public async Task Publish_ToOwnTelemetryTopic_IsReceivedByTelemetryService()
    {
        // Arrange: the running service listens through its $share subscription (any second subscriber in the same
        // group would only get some of the messages, so the test checks what the service stored instead)
        using var device = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleA, Ct);

        // Act
        var result = await device.PublishAsync(Telemetry(MqttTopics.Telemetry(_vehicleA)), Ct);

        // Assert
        result.ReasonCode.ShouldBe(MqttClientPublishReasonCode.Success);
        await Eventually.UntilAsync(
            async _ =>
            {
                await using var scope = fixture.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<TelemetryDbContext>();
                return await db.Database
                    .SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM telemetry.telemetry_points WHERE vehicle_id = {_vehicleA}")
                    .SingleAsync(Ct);
            },
            rows => rows == 1,
            Ct,
            because: "the Telemetry service should receive and store the report");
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
            .WithPayload($$"""{"v":1,"epoch":1,"seq":1,"ts":"2026-12-06T12:00:00Z","lat":40.99,"lon":29.03,"accM":5,"speedKph":0,"batteryPct":80,"locked":true}""")
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();

    private static MqttClientSubscribeOptions SubscribeTo(string topic) =>
        new MqttClientSubscribeOptionsBuilder().WithTopicFilter(topic, MqttQualityOfServiceLevel.AtLeastOnce).Build();
}
