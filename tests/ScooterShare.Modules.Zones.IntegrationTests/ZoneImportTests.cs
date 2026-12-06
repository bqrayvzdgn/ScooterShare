using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using ScooterShare.Modules.Zones.Import;
using ScooterShare.Modules.Zones.Infrastructure;
using ScooterShare.Modules.Zones.Seeding;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Zones.IntegrationTests;

/// <summary>
/// Step 3.1's done criterion ("içe aktarma testi"): a GBFS geofencing_zones.json goes into PostGIS intact, in order,
/// with lon/lat the right way round, and an import never leaves a half-replaced set behind.
/// </summary>
[Collection(ZonesApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class ZoneImportTests(ZonesApiFixture fixture) : IAsyncLifetime
{
    // A point on Kadıköy Rıhtım (the first sample zone), and the service-area centre the simulator uses.
    private const double RihtimLat = 40.9925;
    private const double RihtimLon = 29.0235;
    private const double SimulatorCenterLat = 40.9903;
    private const double SimulatorCenterLon = 29.0290;

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "zones");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Import_WhenSampleFile_StoresZonesAndRulesInFileOrder()
    {
        // Arrange
        var file = await ZonesSeedService.ReadSampleAsync(Ct);

        // Act
        var result = await ImportAsync(file);

        // Assert
        result.Value.ShouldBe(ZoneImportOutcome.Imported);
        var zones = await QueryAsync(db => db.Zones.AsNoTracking().OrderBy(z => z.Priority).ToListAsync(Ct));
        zones.Select(z => z.Name).ShouldBe(["Kadıköy Rıhtım yaya bölgesi", "Moda sahil yavaş bölge", "Yoğurtçu Parkı", "Kadıköy hizmet alanı"]);
        zones.Select(z => z.Priority).ShouldBe([0, 1, 2, 3]);
        zones[0].Rules.ShouldHaveSingleItem().RideThroughAllowed.ShouldBeFalse();
        zones[1].Rules.ShouldHaveSingleItem().MaximumSpeedKph.ShouldBe(10);

        var globalRule = await QueryAsync(db => db.GlobalRules.AsNoTracking().SingleAsync(Ct));
        globalRule.RideEndAllowed.ShouldBeFalse();
        globalRule.RideThroughAllowed.ShouldBeTrue();
        globalRule.VehicleTypeIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task Import_WhenRulesTargetVehicleTypes_RoundTripsTheUuidArrayAndOrder()
    {
        // Arrange
        var typeId = Guid.CreateVersion7();
        var feed = await SampleAsJsonAsync();
        var rules = Features(feed)[0]!["properties"]!["rules"]!.AsArray();
        rules.Insert(0, new JsonObject
        {
            ["vehicle_type_ids"] = new JsonArray(typeId.ToString()),
            ["ride_start_allowed"] = true,
            ["ride_end_allowed"] = false,
            ["ride_through_allowed"] = true,
            ["maximum_speed_kph"] = 6,
        });

        // Act
        await ImportAsync(ToBytes(feed));

        // Assert
        var stored = await QueryAsync(db => db.Zones.AsNoTracking().SingleAsync(z => z.Priority == 0, Ct));
        stored.Rules.OrderBy(r => r.Position).Select(r => r.MaximumSpeedKph).ShouldBe([6, null]);
        stored.Rules.Single(r => r.Position == 0).VehicleTypeIds.ShouldBe([typeId]);
    }

    [Fact]
    public async Task Import_WhenPointIsGivenAsLonLat_PostGisFindsTheRightZone()
    {
        // Arrange
        await ImportAsync(await ZonesSeedService.ReadSampleAsync(Ct));

        // Act: PostGIS points are (x = longitude, y = latitude). ST_Covers counts the boundary as inside, ST_Contains
        // does not: a scooter parked exactly on a zone's edge belongs to the zone.
        var correct = await ZonesCoveringAsync(lon: RihtimLon, lat: RihtimLat);
        var swapped = await ZonesCoveringAsync(lon: RihtimLat, lat: RihtimLon);
        var simulatorCenter = await ZonesCoveringAsync(lon: SimulatorCenterLon, lat: SimulatorCenterLat);

        // Assert: Rıhtım lies inside the service area too; the earlier (smaller priority) zone comes first
        correct.ShouldBe(["Kadıköy Rıhtım yaya bölgesi", "Kadıköy hizmet alanı"]);
        swapped.ShouldBeEmpty("a lat/lon mix-up would put the point in central Asia");
        simulatorCenter.ShouldContain("Kadıköy hizmet alanı");
    }

    [Fact]
    public async Task Import_WhenSearchingByPoint_UsesTheGistIndex()
    {
        // Arrange
        await ImportAsync(await ZonesSeedService.ReadSampleAsync(Ct));

        // Act: with four rows a sequential scan is cheaper, so forbid it to see whether the index can serve the query
        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var off = new NpgsqlCommand("SET LOCAL enable_seqscan = off", connection, transaction))
        {
            await off.ExecuteNonQueryAsync(Ct);
        }

        await using var explain = new NpgsqlCommand(
            "EXPLAIN SELECT id FROM zones.zones WHERE ST_Covers(geom, ST_SetSRID(ST_MakePoint(@lon, @lat), 4326))",
            connection,
            transaction);
        explain.Parameters.AddWithValue("lon", RihtimLon);
        explain.Parameters.AddWithValue("lat", RihtimLat);
        var plan = new StringBuilder();
        await using (var reader = await explain.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                plan.AppendLine(reader.GetString(0));
            }
        }

        // Assert
        plan.ToString().ShouldContain(ZoneConfiguration.AreaIndexName);
    }

    [Fact]
    public async Task Import_WhenSameFileTwice_SkipsTheSecond()
    {
        // Arrange
        var file = await ZonesSeedService.ReadSampleAsync(Ct);
        await ImportAsync(file);
        var firstIds = await QueryAsync(db => db.Zones.AsNoTracking().Select(z => z.Id).OrderBy(id => id).ToListAsync(Ct));

        // Act
        var second = await ImportAsync(file);

        // Assert: nothing rewritten, so the zone IDs are the same and there is one import record
        second.Value.ShouldBe(ZoneImportOutcome.Unchanged);
        var ids = await QueryAsync(db => db.Zones.AsNoTracking().Select(z => z.Id).OrderBy(id => id).ToListAsync(Ct));
        ids.ShouldBe(firstIds);
        (await QueryAsync(db => db.ZoneImports.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Import_WhenNewFile_ReplacesAllZones()
    {
        // Arrange
        await ImportAsync(await ZonesSeedService.ReadSampleAsync(Ct));
        var feed = await SampleAsJsonAsync();
        var features = Features(feed);
        while (features.Count > 1)
        {
            features.RemoveAt(0); // keep only the service area
        }

        // Act
        var result = await ImportAsync(ToBytes(feed));

        // Assert
        result.Value.ShouldBe(ZoneImportOutcome.Imported);
        var zones = await QueryAsync(db => db.Zones.AsNoTracking().ToListAsync(Ct));
        zones.ShouldHaveSingleItem().Name.ShouldBe("Kadıköy hizmet alanı");
        zones[0].Priority.ShouldBe(0);
        (await QueryAsync(db => db.ZoneImports.CountAsync(Ct))).ShouldBe(2);
        (await ZonesCoveringAsync(lon: RihtimLon, lat: RihtimLat)).ShouldBe(["Kadıköy hizmet alanı"]);
    }

    [Fact]
    public async Task Import_WhenFileIsInvalid_KeepsTheCurrentZones()
    {
        // Arrange
        await ImportAsync(await ZonesSeedService.ReadSampleAsync(Ct));
        var feed = await SampleAsJsonAsync();
        feed["data"]!.AsObject().Remove("global_rules");

        // Act
        var result = await ImportAsync(ToBytes(feed));

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("zones.invalid_feed");
        (await QueryAsync(db => db.Zones.CountAsync(Ct))).ShouldBe(4);
        (await QueryAsync(db => db.GlobalRules.CountAsync(Ct))).ShouldBe(1);
        (await QueryAsync(db => db.ZoneImports.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task StartAsync_WhenSeedIsEnabled_ImportsTheSampleZones()
    {
        // Arrange: the same service the host registers, with the seed switched on
        var seed = new ZonesSeedService(
            fixture.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ZonesSeedOptions { Enabled = true }),
            NullLogger<ZonesSeedService>.Instance);

        // Act
        await seed.StartAsync(Ct);

        // Assert
        (await QueryAsync(db => db.Zones.CountAsync(Ct))).ShouldBe(4);
        (await ZonesCoveringAsync(lon: SimulatorCenterLon, lat: SimulatorCenterLat)).ShouldContain("Kadıköy hizmet alanı");
    }

    private async Task<BuildingBlocks.Domain.Result<ZoneImportOutcome>> ImportAsync(byte[] file)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ZoneImporter>().ImportAsync(file, Ct);
    }

    private Task<List<string>> ZonesCoveringAsync(double lon, double lat) =>
        QueryAsync(db => db.Database
            .SqlQuery<string>($"SELECT name AS \"Value\" FROM zones.zones WHERE ST_Covers(geom, ST_SetSRID(ST_MakePoint({lon}, {lat}), 4326)) ORDER BY priority")
            .ToListAsync(Ct));

    private async Task<T> QueryAsync<T>(Func<ZonesDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ZonesDbContext>());
    }

    private static async Task<JsonObject> SampleAsJsonAsync() =>
        JsonNode.Parse(await ZonesSeedService.ReadSampleAsync(Ct))!.AsObject();

    private static JsonArray Features(JsonObject feed) => feed["data"]!["geofencing_zones"]!["features"]!.AsArray();

    private static byte[] ToBytes(JsonObject feed) => Encoding.UTF8.GetBytes(feed.ToJsonString());
}
