using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MQTTnet;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Telemetry.Infrastructure;
using ScooterShare.TestInfrastructure;
using FleetVehicleRegistered = ScooterShare.Modules.Fleet.Contracts.VehicleRegistered;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// Device user creation ("cihaz kullanıcısı üretimi"): Fleet's real <c>VehicleRegistered</c> travels through RabbitMQ,
/// Telemetry's <c>[MessageUrn]</c> copy receives it, and the scooter can then log in with its derived password.
/// </summary>
/// <remarks>
/// The test publishes from a separate bus (<see cref="FleetSideBus"/>) to stand in for Fleet's Outbox in the API process.
/// </remarks>
[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class VehicleRegisteredProvisioningTests(TelemetryServiceFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "telemetry");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Consume_WhenVehicleIsRegistered_DeviceCanConnectWithDerivedPassword()
    {
        // Arrange
        var registered = NewEvent(Guid.CreateVersion7());

        // Act
        await PublishAsync(registered);

        // Assert
        var device = await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.VehicleId == registered.VehicleId, Ct)),
            d => d is not null,
            Ct,
            because: "Telemetry should store the device after provisioning it on the broker");
        device!.MqttUsername.ShouldBe(registered.VehicleId.ToString());
        device.RegisteredAt.ShouldBe(registered.OccurredAt);

        using var client = await TestMqttClients.ConnectDeviceAsync(fixture, registered.VehicleId, Ct);
        client.IsConnected.ShouldBeTrue();
    }

    [Fact]
    public async Task Consume_WhenSameEventArrivesTwice_ProvisionsTheDeviceOnce()
    {
        // Arrange: "what happens if this message comes twice?" (CLAUDE.md)
        var registered = NewEvent(Guid.CreateVersion7());

        var counter = fixture.Services.GetRequiredService<ConsumedCounter>();
        var consumedBefore = counter.VehicleRegistered;

        // Act: same EventId twice, as a redelivery after a lost acknowledgement would look
        await PublishAsync(registered);
        await PublishAsync(registered);

        // Assert: both copies were consumed, the Inbox recorded the event once, and there is one device row
        await Eventually.UntilAsync(
            _ => Task.FromResult(counter.VehicleRegistered - consumedBefore),
            count => count >= 2,
            Ct,
            because: "both copies should be consumed (the second one skipped by the Inbox)");

        var inboxRows = await QueryAsync(db => db.Set<InboxMessage>().AsNoTracking().CountAsync(m => m.MessageId == registered.EventId, Ct));
        inboxRows.ShouldBe(1);

        var rows = await QueryAsync(db => db.Devices.AsNoTracking().CountAsync(d => d.VehicleId == registered.VehicleId, Ct));
        rows.ShouldBe(1);

        using var client = await TestMqttClients.ConnectDeviceAsync(fixture, registered.VehicleId, Ct);
        client.IsConnected.ShouldBeTrue();
    }

    [Fact]
    public async Task Consume_WhenVehicleIsRegisteredAgainWithNewEvent_KeepsOneDeviceAndWorkingLogin()
    {
        // Arrange: a different EventId for the same vehicle passes the Inbox, so the handler itself must be idempotent
        var vehicleId = Guid.CreateVersion7();
        var first = NewEvent(vehicleId);
        var second = NewEvent(vehicleId);

        // Act
        await PublishAsync(first);
        await PublishAsync(second);

        // Assert
        await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Set<InboxMessage>().AsNoTracking().CountAsync(m => m.MessageId == first.EventId || m.MessageId == second.EventId, Ct)),
            count => count == 2,
            Ct,
            because: "both events should be processed");

        var rows = await QueryAsync(db => db.Devices.AsNoTracking().CountAsync(d => d.VehicleId == vehicleId, Ct));
        rows.ShouldBe(1);

        using var client = await TestMqttClients.ConnectDeviceAsync(fixture, vehicleId, Ct);
        client.IsConnected.ShouldBeTrue();
    }

    /// <summary>A fixed, microsecond-exact time: PostgreSQL stores microseconds, so the value round-trips unchanged.</summary>
    private static readonly DateTimeOffset RegisteredAt = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private static FleetVehicleRegistered NewEvent(Guid vehicleId) => new()
    {
        VehicleId = vehicleId,
        VehicleTypeId = Guid.CreateVersion7(),
        OccurredAt = RegisteredAt,
    };

    private Task PublishAsync(FleetVehicleRegistered message) => fixture.FleetBus.PublishAsync(message, Ct);

    private async Task<T> QueryAsync<T>(Func<TelemetryDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TelemetryDbContext>());
    }
}
