using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Seeding;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Fleet.IntegrationTests;

/// <summary>
/// Step 1.2 "done" criterion: seeding stores the vehicle type and the vehicles, every vehicle publishes
/// <see cref="VehicleRegistered"/> through the Outbox, and running the seed again (or twice at once) changes nothing.
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class FleetSeedTests(FleetApiFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "fleet");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Seed_WhenDatabaseIsEmpty_StoresOneTypeAndTheConfiguredVehicles()
    {
        // Act
        await SeedAsync();

        // Assert
        var type = await QueryAsync(db => db.VehicleTypes.AsNoTracking().SingleAsync(Ct));
        type.Code.ShouldBe(FleetSeeder.VehicleTypeCode);
        type.FormFactor.ShouldBe(VehicleFormFactor.ScooterStanding);

        var vehicles = await QueryAsync(db => db.Vehicles.AsNoTracking().OrderBy(v => v.Code).ToListAsync(Ct));
        vehicles.Select(v => v.Code).ShouldBe(["KDK-0001", "KDK-0002", "KDK-0003", "KDK-0004", "KDK-0005"]);
        vehicles.ShouldAllBe(v => v.VehicleTypeId == type.Id && v.State == VehicleState.Unknown);
    }

    [Fact]
    public async Task Seed_WhenDatabaseIsEmpty_PublishesVehicleRegisteredForEveryVehicle()
    {
        // Act
        await SeedAsync();

        // Assert: one event per vehicle went through the Outbox and was handed to RabbitMQ
        var published = await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Set<OutboxMessage>().AsNoTracking().Where(m => m.Type.Contains(nameof(VehicleRegistered))).ToListAsync(Ct)),
            messages => messages.Count == FleetApiFixture.SeedVehicleCount && messages.All(m => m.ProcessedAt != null),
            Ct,
            because: "every seeded vehicle should publish VehicleRegistered through the Outbox");

        var vehicleIds = await QueryAsync(db => db.Vehicles.AsNoTracking().Select(v => v.Id.Value.ToString()).ToListAsync(Ct));
        foreach (var vehicleId in vehicleIds)
        {
            published.Count(m => m.Payload.Contains(vehicleId, StringComparison.Ordinal)).ShouldBe(1);
        }
    }

    [Fact]
    public async Task Seed_WhenRunTwice_AddsNothingTheSecondTime()
    {
        // Arrange
        await SeedAsync();

        // Act: an application restart runs the seed again.
        await SeedAsync();

        // Assert: no new rows and, just as important, no second VehicleRegistered for the same vehicle.
        (await QueryAsync(db => db.VehicleTypes.CountAsync(Ct))).ShouldBe(1);
        (await QueryAsync(db => db.Vehicles.CountAsync(Ct))).ShouldBe(FleetApiFixture.SeedVehicleCount);
        (await QueryAsync(db => db.Set<OutboxMessage>().CountAsync(Ct))).ShouldBe(FleetApiFixture.SeedVehicleCount);
    }

    [Fact]
    public async Task Seed_WhenTwoInstancesRunAtTheSameTime_RegistersEveryVehicleOnce()
    {
        // Act: two API instances start together and both see an empty table.
        await Task.WhenAll(SeedAsync(), SeedAsync());

        // Assert: the unique indexes decide who wins; the loser skips quietly instead of failing the startup.
        (await QueryAsync(db => db.VehicleTypes.CountAsync(Ct))).ShouldBe(1);
        (await QueryAsync(db => db.Vehicles.CountAsync(Ct))).ShouldBe(FleetApiFixture.SeedVehicleCount);
        (await QueryAsync(db => db.Set<OutboxMessage>().CountAsync(Ct))).ShouldBe(FleetApiFixture.SeedVehicleCount);
    }

    [Fact]
    public async Task VehiclesTable_WhenTwoRowsShareACode_RejectsTheSecondWithTheUniqueIndex()
    {
        // Arrange: bypass the application on purpose, to prove the database itself enforces uniqueness.
        await SeedAsync();
        var existing = await QueryAsync(db => db.Vehicles.AsNoTracking().FirstAsync(Ct));

        // Act
        var duplicate = await Should.ThrowAsync<PostgresException>(() => ExecuteSqlAsync(
            $"INSERT INTO fleet.vehicles (id, code, vehicle_type_id, vehicle_state, registered_at) VALUES ({Guid.NewGuid()}, {existing.Code}, {existing.VehicleTypeId.Value}, {"unknown"}, {DateTimeOffset.UtcNow})"));

        // Assert
        duplicate.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        duplicate.ConstraintName.ShouldBe(VehicleConfiguration.CodeIndexName);
    }

    [Fact]
    public async Task VehicleTypesTable_WhenTwoRowsShareACode_RejectsTheSecondWithTheUniqueIndex()
    {
        // Arrange
        await SeedAsync();

        // Act
        var duplicate = await Should.ThrowAsync<PostgresException>(() => ExecuteSqlAsync(
            $"INSERT INTO fleet.vehicle_types (id, code, form_factor, propulsion, max_range_m) VALUES ({Guid.NewGuid()}, {FleetSeeder.VehicleTypeCode}, {"scooter_standing"}, {"electric"}, {1000})"));

        // Assert
        duplicate.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        duplicate.ConstraintName.ShouldBe(VehicleTypeConfiguration.CodeIndexName);
    }

    // ---- Helpers ----

    private async Task SeedAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(Ct);
    }

    private async Task<int> ExecuteSqlAsync(FormattableString sql)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FleetDbContext>().Database.ExecuteSqlInterpolatedAsync(sql, Ct);
    }

    private async Task<T> QueryAsync<T>(Func<FleetDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }
}
