using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MQTTnet;
using MQTTnet.Protocol;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;
using ScooterShare.Telemetry.Infrastructure;
using ScooterShare.Telemetry.Ingestion;
using ScooterShare.TestInfrastructure;
using StackExchange.Redis;
using FleetVehicleRegistered = ScooterShare.Modules.Fleet.Contracts.VehicleRegistered;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// Step 2.3 "done" criterion: a scooter's report travels MQTT → validation → the partitioned history table, the Redis
/// state and (throttled) <c>VehiclePositionChanged</c> on RabbitMQ, all on real containers.
/// </summary>
[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class TelemetryIngestionTests(TelemetryServiceFixture fixture) : IAsyncLifetime
{
    private readonly Guid _vehicleId = Guid.CreateVersion7();
    private readonly DateTimeOffset _now = TimeProvider.System.GetUtcNow();
    private IMqttClient? _device;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        // Provision the scooter the real way: Fleet's event → broker user + devices row.
        await fixture.FleetBus.PublishAsync(
            new FleetVehicleRegistered { VehicleId = _vehicleId, VehicleTypeId = Guid.CreateVersion7(), OccurredAt = _now },
            Ct);
        await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Devices.AsNoTracking().AnyAsync(d => d.Id == _vehicleId, Ct)),
            exists => exists,
            Ct,
            because: "Telemetry should provision the scooter");

        _device = await TestMqttClients.ConnectDeviceAsync(fixture, _vehicleId, Ct);

        // A previous test may have restarted the ingestion service.
        await fixture.WaitUntilIngestionListensAsync(Ct);
    }

    public ValueTask DisposeAsync()
    {
        _device?.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Ingest_WhenScooterReports_StoresPointInTodaysPartitionAndRedisState()
    {
        // Act
        await PublishAsync(Report(seq: 1));

        // Assert: the row sits in the physical table for its UTC day, not in the default partition
        var partition = await WaitForPartitionAsync(seq: 1);
        partition.ShouldBe(string.Create(CultureInfo.InvariantCulture, $"telemetry.telemetry_points_{_now.UtcDateTime:yyyyMMdd}"));

        var state = await Eventually.UntilAsync(
            _ => RedisStateAsync(),
            s => s.Length > 0,
            Ct,
            because: "the latest state should be cached in Redis");
        state.Single(f => f.Name == "seq").Value.ToString().ShouldBe("1");
        state.Single(f => f.Name == "batteryPct").Value.ToString().ShouldBe("77");
    }

    [Fact]
    public async Task Ingest_WhenSameMessageArrivesTwice_StoresOneRow()
    {
        // Arrange: QoS 1 is "at least once"; a lost PUBACK makes the device send the same message again
        var report = Report(seq: 1);

        // Act
        await PublishAsync(report);
        await PublishAsync(report);
        await PublishAsync(Report(seq: 2));

        // Assert: seq 2 is processed after both copies (same session, same topic → in order)
        await WaitForPartitionAsync(seq: 2);
        var rows = await QueryAsync(db => db.Database
            .SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM telemetry.telemetry_points WHERE vehicle_id = {_vehicleId}")
            .SingleAsync(Ct));
        rows.ShouldBe(2);
    }

    [Fact]
    public async Task Ingest_WhenAMessageIsInvalid_KeepsProcessingTheNextOnes()
    {
        // Arrange
        var garbage = new MqttApplicationMessageBuilder()
            .WithTopic(MqttTopics.Telemetry(_vehicleId))
            .WithPayload("""{"v":1,"this":"is not a report"}""")
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();

        // Act
        await _device!.PublishAsync(garbage, Ct);
        await PublishAsync(Report(seq: 1));

        // Assert: the bad message was dropped, the pipeline (and the subscription) is still alive
        await WaitForPartitionAsync(seq: 1);
    }

    [Fact]
    public async Task Ingest_WhenParkedScooterMoves_PublishesVehiclePositionChangedOnlyForRealMoves()
    {
        // Act: first fix, then ~10 m of GPS jitter, then a real move of ~110 m
        await PublishAsync(Report(seq: 1, lat: 40.9900));
        await PublishAsync(Report(seq: 2, lat: 40.9901));
        await PublishAsync(Report(seq: 3, lat: 40.9910));

        // Assert
        await WaitForPartitionAsync(seq: 3);
        var positions = await Eventually.UntilAsync(
            _ => Task.FromResult(fixture.FleetBus.Positions.Where(p => p.VehicleId == _vehicleId).ToList()),
            list => list.Count >= 2,
            Ct,
            because: "the first fix and the real move should reach the monolith");
        positions.Select(p => p.Location.Lat).ShouldBe([40.9900, 40.9910]);
        positions.ShouldAllBe(p => !p.IsOnTrip && p.BatteryPct == 77);
    }

    [Fact]
    public async Task Ingest_WhenServiceWasDown_ReceivesTheMissedMessagesFromItsPersistentSession()
    {
        // Arrange: the ingestion subscriber disconnects, but its session (and subscription) stays on the broker
        var ingestion = fixture.Services.GetServices<IHostedService>().OfType<TelemetryIngestionService>().Single();
        await ingestion.StopAsync(Ct);

        // Act: the scooter keeps reporting while Telemetry is away, then Telemetry comes back
        await PublishAsync(Report(seq: 1));
        await ingestion.StartAsync(Ct);

        // Assert: the broker kept the QoS 1 message for the session and delivers it after the reconnect
        await WaitForPartitionAsync(seq: 1);
        await fixture.WaitUntilIngestionListensAsync(Ct);
    }

    private TelemetryPayload Report(long seq, double lat = 40.99) => new()
    {
        V = MqttPayloads.CurrentVersion,
        Epoch = 1,
        Seq = seq,
        Ts = _now.AddSeconds(seq),
        Lat = lat,
        Lon = 29.03,
        AccM = 5,
        SpeedKph = 0,
        BatteryPct = 77,
        Locked = true,
    };

    private async Task PublishAsync(TelemetryPayload payload)
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(MqttTopics.Telemetry(_vehicleId))
            .WithPayload(MqttPayloads.Serialize(payload))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        var result = await _device!.PublishAsync(message, Ct);
        result.ReasonCode.ShouldBe(MqttClientPublishReasonCode.Success);
    }

    /// <summary>Waits for the row and returns the partition (physical table) PostgreSQL routed it to.</summary>
    private Task<string?> WaitForPartitionAsync(long seq) =>
        Eventually.UntilAsync(
            _ => QueryAsync(db => db.Database
                .SqlQuery<string>($"SELECT tableoid::regclass::text AS \"Value\" FROM telemetry.telemetry_points WHERE vehicle_id = {_vehicleId} AND seq = {seq}")
                .SingleOrDefaultAsync(Ct)),
            partition => partition is not null,
            Ct,
            because: $"report {seq} should be stored");

    private async Task<HashEntry[]> RedisStateAsync()
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(fixture.RedisConnectionString);
        return await redis.GetDatabase().HashGetAllAsync(VehicleStateCache.KeyFor(_vehicleId));
    }

    private async Task<T> QueryAsync<T>(Func<TelemetryDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TelemetryDbContext>());
    }
}
