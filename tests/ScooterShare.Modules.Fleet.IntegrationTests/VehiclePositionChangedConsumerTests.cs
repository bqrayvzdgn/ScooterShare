using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Infrastructure.Geo;
using ScooterShare.Modules.Fleet.Seeding;
using ScooterShare.Telemetry.Contracts.Vehicles;
using ScooterShare.TestInfrastructure;
using StackExchange.Redis;

namespace ScooterShare.Modules.Fleet.IntegrationTests;

/// <summary>
/// Step 2.3, Fleet side: Telemetry's <see cref="VehiclePositionChanged"/> moves the vehicle in PostgreSQL and on the
/// Redis map; a duplicate or an out-of-order event changes nothing.
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class VehiclePositionChangedConsumerTests(FleetApiFixture fixture) : IAsyncLifetime
{
    private static readonly GeoPoint Kadikoy = new(40.9903, 29.0290);
    private static readonly GeoPoint Moda = new(40.9810, 29.0260);
    private static readonly DateTimeOffset ReportedAt = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "fleet");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _reset.ResetAsync(Ct);
        var redis = fixture.Services.GetRequiredService<IConnectionMultiplexer>();
        foreach (var server in redis.GetServers())
        {
            await server.FlushDatabaseAsync();
        }

        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Consume_WhenFirstPositionArrives_StoresLocationAndPutsVehicleOnTheMap()
    {
        // Arrange
        var vehicleId = await AnyVehicleAsync();
        var changed = Position(vehicleId, Kadikoy, ReportedAt, batteryPct: 64);

        // Act
        await PublishAsync(changed);

        // Assert
        var vehicle = await WaitForInboxThenLoadAsync(changed.EventId, vehicleId);
        vehicle.LastLocation.ShouldBe(Kadikoy);
        vehicle.BatteryPct.ShouldBe(64);
        vehicle.State.ShouldBe(VehicleState.Available);
        var onMap = await GeoPositionAsync(vehicle);
        onMap.ShouldNotBeNull();
        onMap.Value.Latitude.ShouldBe(Kadikoy.Lat, tolerance: 0.0001);
    }

    [Fact]
    public async Task Consume_WhenSameEventArrivesTwice_RecordsItOnce()
    {
        // Arrange: "what happens if this message comes twice?" (CLAUDE.md)
        var vehicleId = await AnyVehicleAsync();
        var changed = Position(vehicleId, Kadikoy, ReportedAt, batteryPct: 64);

        // Act
        await PublishAsync(changed);
        await PublishAsync(changed);

        // Assert
        var vehicle = await WaitForInboxThenLoadAsync(changed.EventId, vehicleId);
        vehicle.LastLocation.ShouldBe(Kadikoy);
        (await QueryAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == changed.EventId, Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Consume_WhenOlderPositionArrivesLate_KeepsTheNewerOne()
    {
        // Arrange: the newer report was consumed first
        var vehicleId = await AnyVehicleAsync();
        var newer = Position(vehicleId, Moda, ReportedAt.AddSeconds(10), batteryPct: 60);
        await PublishAsync(newer);
        await WaitForInboxThenLoadAsync(newer.EventId, vehicleId);

        // Act
        var older = Position(vehicleId, Kadikoy, ReportedAt, batteryPct: 64);
        await PublishAsync(older);

        // Assert: both events consumed, the database and the map still show the newer position
        var vehicle = await WaitForInboxThenLoadAsync(older.EventId, vehicleId);
        vehicle.LastLocation.ShouldBe(Moda);
        vehicle.LastSeenAt.ShouldBe(newer.DeviceTs);
        var onMap = await GeoPositionAsync(vehicle);
        onMap.ShouldNotBeNull();
        onMap.Value.Latitude.ShouldBe(Moda.Lat, tolerance: 0.0001);
    }

    private static VehiclePositionChanged Position(VehicleId vehicleId, GeoPoint location, DateTimeOffset at, int batteryPct) => new()
    {
        VehicleId = vehicleId.Value,
        Location = location,
        AccuracyM = 5,
        SpeedKph = 0,
        BatteryPct = batteryPct,
        DeviceTs = at,
        IsOnTrip = false,
        OccurredAt = at,
    };

    private Task PublishAsync(VehiclePositionChanged message) =>
        fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);

    private Task<VehicleId> AnyVehicleAsync() =>
        QueryAsync(db => db.Vehicles.AsNoTracking().OrderBy(v => v.Code).Select(v => v.Id).FirstAsync(Ct));

    private async Task<Vehicle> WaitForInboxThenLoadAsync(Guid eventId, VehicleId vehicleId)
    {
        await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == eventId, Ct)),
            count => count == 1,
            Ct,
            because: "Fleet should consume the position event");
        return await QueryAsync(db => db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicleId, Ct));
    }

    private async Task<GeoPosition?> GeoPositionAsync(Vehicle vehicle) =>
        await fixture.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase()
            .GeoPositionAsync(FleetGeoIndex.AvailableKey(vehicle.VehicleTypeId), vehicle.Id.Value.ToString("D"));

    private async Task<T> QueryAsync<T>(Func<FleetDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }
}
