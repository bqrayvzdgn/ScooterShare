extern alias simulator;

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MQTTnet;
using MQTTnet.Protocol;
using simulator::ScooterShare.Simulator.Devices;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;
using ScooterShare.Telemetry.Provisioning;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// Step 2.2 "done" criterion: the simulator's messages are visible on the real broker. Covers the retained
/// <c>status</c>, the boot event, periodic telemetry and the Last Will.
/// </summary>
[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class SimulatorMessagesTests(TelemetryServiceFixture fixture) : IAsyncLifetime
{
    private static readonly TimeSpan ParkedInterval = TimeSpan.FromSeconds(30);

    private readonly Guid _vehicleId = Guid.CreateVersion7();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
    private ScooterDevice? _device;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var brokerAccess = fixture.Services.GetRequiredService<BrokerAccessManager>();
        await brokerAccess.EnsureClientAsync(
            DeviceCredentials.Username(_vehicleId),
            DeviceCredentials.DerivePassword(TelemetryServiceFixture.ProvisioningSecret, _vehicleId),
            "Scooter",
            [BrokerAccessPolicy.DeviceRole],
            Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_device is not null)
        {
            await _device.DisposeAsync();
        }
    }

    [Fact]
    public async Task Start_WhenConnected_PublishesBootEventAndFirstTelemetry()
    {
        // Arrange
        using var observer = await TestMqttClients.ConnectObserverAsync(fixture, Ct);
        var messages = await RecordAsync(observer, MqttTopics.For(_vehicleId, "#"));

        // Act
        StartDevice();

        // Assert
        var boot = await WaitForAsync(messages, MqttTopics.Events(_vehicleId));
        var bootEvent = MqttPayloads.Deserialize<DeviceEventPayload>(boot.Payload.FirstSpan)!;
        bootEvent.Type.ShouldBe(DeviceEventTypes.Boot);
        bootEvent.Epoch.ShouldBe(7);

        var report = await WaitForAsync(messages, MqttTopics.Telemetry(_vehicleId));
        var telemetry = MqttPayloads.Deserialize<TelemetryPayload>(report.Payload.FirstSpan)!;
        telemetry.V.ShouldBe(1);
        telemetry.Epoch.ShouldBe(7);
        telemetry.Seq.ShouldBeGreaterThan(bootEvent.Seq);
        telemetry.Lat.ShouldBe(40.99);
        telemetry.Locked.ShouldBeTrue();
    }

    [Fact]
    public async Task Start_WhenConnected_LeavesRetainedOnlineStatusForLateSubscribers()
    {
        // Arrange
        StartDevice();
        await Eventually.UntilAsync(_ => Task.FromResult(_device!.IsConnected), connected => connected, Ct, because: "the scooter should connect");

        // Act: a subscriber that arrives after the scooter connected
        using var observer = await TestMqttClients.ConnectObserverAsync(fixture, Ct);
        var messages = await RecordAsync(observer, MqttTopics.Status(_vehicleId));

        // Assert: the broker hands over the stored (retained) status at once
        var status = await WaitForAsync(messages, MqttTopics.Status(_vehicleId), m => Online(m) == true);
        status.Retain.ShouldBeTrue();
    }

    [Fact]
    public async Task Tick_WhenParkedIntervalPasses_PublishesNextReportWithHigherSeq()
    {
        // Arrange
        using var observer = await TestMqttClients.ConnectObserverAsync(fixture, Ct);
        var messages = await RecordAsync(observer, MqttTopics.Telemetry(_vehicleId));
        StartDevice();
        var first = MqttPayloads.Deserialize<TelemetryPayload>((await WaitForAsync(messages, MqttTopics.Telemetry(_vehicleId))).Payload.FirstSpan)!;

        // Act: move the device's clock forward; repeat in case the device had not started waiting yet
        var reports = await Eventually.UntilAsync(
            _ =>
            {
                _time.Advance(ParkedInterval);
                return Task.FromResult(messages.Count(m => m.Topic == MqttTopics.Telemetry(_vehicleId)));
            },
            count => count >= 2,
            Ct,
            because: "a parked scooter reports every 30 seconds of device time");

        // Assert
        reports.ShouldBeGreaterThanOrEqualTo(2);
        var second = MqttPayloads.Deserialize<TelemetryPayload>(messages.Where(m => m.Topic == MqttTopics.Telemetry(_vehicleId)).ElementAt(1).Payload.FirstSpan)!;
        second.Seq.ShouldBeGreaterThan(first.Seq);
        second.Ts.ShouldBeGreaterThan(first.Ts);
    }

    [Fact]
    public async Task ConnectionLoss_WhenLinkDies_BrokerPublishesLastWillOffline()
    {
        // Arrange
        using var observer = await TestMqttClients.ConnectObserverAsync(fixture, Ct);
        var messages = await RecordAsync(observer, MqttTopics.Status(_vehicleId));
        StartDevice();
        await WaitForAsync(messages, MqttTopics.Status(_vehicleId), m => Online(m) == true);

        // Act: the device cannot say goodbye itself
        await _device!.SimulateConnectionLossAsync(Ct);

        // Assert: the broker speaks for it, and keeps the offline status for later subscribers
        var will = await WaitForAsync(messages, MqttTopics.Status(_vehicleId), m => Online(m) == false);
        will.ShouldNotBeNull();

        using var lateObserver = await TestMqttClients.ConnectObserverAsync(fixture, Ct);
        var late = await RecordAsync(lateObserver, MqttTopics.Status(_vehicleId));
        await WaitForAsync(late, MqttTopics.Status(_vehicleId), m => Online(m) == false && m.Retain);
    }

    private void StartDevice()
    {
        var state = new DeviceState { VehicleId = _vehicleId, Epoch = 7, Lat = 40.99, Lon = 29.03, BatteryPct = 80 };
        _device = new ScooterDevice(
            state,
            DeviceCredentials.DerivePassword(TelemetryServiceFixture.ProvisioningSecret, _vehicleId),
            new ScooterDeviceOptions
            {
                MqttHost = fixture.MqttHost,
                MqttPort = fixture.MqttPort,
                ParkedInterval = ParkedInterval,
                ReconnectDelay = TimeSpan.FromMilliseconds(200),
            },
            _time,
            NullLogger<ScooterDevice>.Instance);
        _device.Start();
    }

    private static bool? Online(MqttApplicationMessage message) =>
        MqttPayloads.Deserialize<StatusPayload>(message.Payload.FirstSpan)?.Online;

    private static async Task<ConcurrentQueue<MqttApplicationMessage>> RecordAsync(IMqttClient client, string topicFilter)
    {
        var messages = new ConcurrentQueue<MqttApplicationMessage>();
        client.ApplicationMessageReceivedAsync += args =>
        {
            messages.Enqueue(args.ApplicationMessage);
            return Task.CompletedTask;
        };
        var result = await client.SubscribeAsync(
            new MqttClientSubscribeOptionsBuilder().WithTopicFilter(topicFilter, MqttQualityOfServiceLevel.AtLeastOnce).Build(),
            Ct);
        result.Items.ShouldHaveSingleItem().ResultCode.ShouldBe(MqttClientSubscribeResultCode.GrantedQoS1);
        return messages;
    }

    private static Task<MqttApplicationMessage> WaitForAsync(
        ConcurrentQueue<MqttApplicationMessage> messages, string topic, Func<MqttApplicationMessage, bool>? match = null) =>
        Eventually.UntilAsync(
            _ => Task.FromResult(messages.FirstOrDefault(m => m.Topic == topic && (match?.Invoke(m) ?? true))),
            m => m is not null,
            Ct,
            because: $"a message on {topic} should arrive")!;
}
