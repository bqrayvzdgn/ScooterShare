using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Seeding;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Fleet.IntegrationTests;

/// <summary>
/// Step 1.3 against a real PostgreSQL: a transition, its <c>vehicle_state_history</c> row and its
/// <see cref="VehicleStateChanged"/> Outbox message are saved in one <c>SaveChanges</c>, and the new columns
/// survive a round trip through the database.
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class VehicleStateHistoryTests(FleetApiFixture fixture) : IAsyncLifetime
{
    private const string Source = "integration-test";
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "fleet");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Apply_WhenSaved_StoresOneHistoryRowPerTransition()
    {
        // Arrange
        var vehicleId = await SeedOneVehicleAsync();
        var correlationId = Guid.CreateVersion7();

        // Act
        await ApplyAndSaveAsync(vehicleId, VehicleEventType.Located, Now, correlationId: null);
        await ApplyAndSaveAsync(vehicleId, VehicleEventType.ReservationStart, Now.AddMinutes(1), correlationId);

        // Assert
        var history = await QueryAsync(db => db.Set<VehicleStateTransition>().AsNoTracking()
            .Where(t => t.VehicleId == vehicleId).OrderBy(t => t.OccurredAt).ToListAsync(Ct));
        history.Select(t => (t.FromState, t.ToState, t.EventType)).ShouldBe(
        [
            (VehicleState.Unknown, VehicleState.Available, VehicleEventType.Located),
            (VehicleState.Available, VehicleState.Reserved, VehicleEventType.ReservationStart),
        ]);
        history.ShouldAllBe(t => t.Source == Source);
        history[1].CorrelationId.ShouldBe(correlationId);
    }

    [Fact]
    public async Task Apply_WhenSaved_PublishesVehicleStateChangedThroughTheOutbox()
    {
        // Arrange
        var vehicleId = await SeedOneVehicleAsync();

        // Act
        await ApplyAndSaveAsync(vehicleId, VehicleEventType.Located, Now, correlationId: null);

        // Assert: the payload speaks MDS (snake_case strings), not our C# enum names.
        var published = await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Set<OutboxMessage>().AsNoTracking().Where(m => m.Type.Contains(nameof(VehicleStateChanged))).ToListAsync(Ct)),
            messages => messages.Count == 1 && messages[0].ProcessedAt != null,
            Ct,
            because: "the transition should publish exactly one VehicleStateChanged through the Outbox");

        var payload = published[0].Payload;
        payload.ShouldContain(vehicleId.Value.ToString(), Case.Insensitive);
        payload.ShouldContain("\"unknown\"");
        payload.ShouldContain("\"available\"");
        payload.ShouldContain("\"located\"");
    }

    [Fact]
    public async Task Apply_WhenCommsLostIsSaved_ReloadsStateBeforeCommsLostAndContactability()
    {
        // Arrange
        var vehicleId = await SeedOneVehicleAsync();
        await ApplyAndSaveAsync(vehicleId, VehicleEventType.Located, Now, correlationId: null);

        // Act
        await ApplyAndSaveAsync(vehicleId, VehicleEventType.CommsLost, Now.AddMinutes(1), correlationId: null);

        // Assert
        var vehicle = await QueryAsync(db => db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicleId, Ct));
        vehicle.State.ShouldBe(VehicleState.NonContactable);
        vehicle.StateBeforeCommsLost.ShouldBe(VehicleState.Available);
        vehicle.LastEventType.ShouldBe(VehicleEventType.CommsLost);
        vehicle.IsContactable.ShouldBeFalse();
    }

    [Fact]
    public async Task Seed_WhenVehicleIsRegistered_StartsContactableWithNoHistory()
    {
        // Act
        var vehicleId = await SeedOneVehicleAsync();

        // Assert
        var vehicle = await QueryAsync(db => db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicleId, Ct));
        vehicle.IsContactable.ShouldBeTrue();
        vehicle.LastEventType.ShouldBeNull();
        (await QueryAsync(db => db.Set<VehicleStateTransition>().CountAsync(Ct))).ShouldBe(0);
    }

    // ---- Helpers ----

    private async Task<VehicleId> SeedOneVehicleAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(Ct);
        return await scope.ServiceProvider.GetRequiredService<FleetDbContext>().Vehicles
            .OrderBy(v => v.Code).Select(v => v.Id).FirstAsync(Ct);
    }

    private async Task ApplyAndSaveAsync(VehicleId vehicleId, VehicleEventType eventType, DateTimeOffset at, Guid? correlationId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        var vehicle = await db.Vehicles.SingleAsync(v => v.Id == vehicleId, Ct);

        vehicle.Apply(eventType, at, Source, correlationId).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private async Task<T> QueryAsync<T>(Func<FleetDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }
}
