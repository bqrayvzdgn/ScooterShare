using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Infrastructure.Geo;
using ScooterShare.Modules.Fleet.Seeding;
using ScooterShare.TestInfrastructure;
using StackExchange.Redis;

namespace ScooterShare.Modules.Fleet.IntegrationTests;

public sealed record NearbyVehicleDto(Guid Id, string Code, Guid VehicleTypeId, double Lat, double Lon, int DistanceM, int? BatteryPct);

public sealed record NearbyVehiclesDto(IReadOnlyList<NearbyVehicleDto> Vehicles);

/// <summary>
/// Step 1.4 "done" criterion: <c>GET /vehicles/nearby</c> answers from the Redis GEO set, the set follows state
/// changes through <see cref="VehicleStateChanged"/>, it is rebuilt from PostgreSQL at startup, and the search
/// falls back to PostGIS when Redis is unreachable.
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class NearbyVehiclesTests(FleetApiFixture fixture) : IAsyncLifetime
{
    private const string Source = "integration-test";
    private const double MetresPerDegreeLat = 111_320;

    // Kadıköy; the test vehicles are placed at known distances from here.
    private static readonly GeoPoint Center = new(40.9903, 29.0290);

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "fleet");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _reset.ResetAsync(Ct);
        await FlushRedisAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task GetNearby_WhenVehiclesAround_ReturnsOnlyAvailableInRadiusSortedByDistance()
    {
        // Arrange: 0001 at 300 m, 0002 at 100 m, 0003 at 2 km (outside), 0004 at 50 m but taken off the street,
        // 0005 never reported a position (still unknown).
        await SeedAsync();
        await PlaceAsync("KDK-0001", North(Center, 300));
        await PlaceAsync("KDK-0002", East(Center, 100));
        await PlaceAsync("KDK-0003", North(Center, 2_000));
        await PlaceAsync("KDK-0004", North(Center, 50));
        await ApplyAsync("KDK-0004", VehicleEventType.RebalancePickUp);
        var http = await CreateSignedInClientAsync();

        // Act: the map is filled by the consumer, asynchronously, so poll until it settles.
        var result = await Eventually.UntilAsync(
            _ => GetNearbyAsync(http, Center, radiusM: 500),
            r => r.Vehicles.Count == 2,
            Ct,
            because: "the two available vehicles within 500 m should appear on the map");

        // Assert
        result.Vehicles.Select(v => v.Code).ShouldBe(["KDK-0002", "KDK-0001"]);
        result.Vehicles[0].DistanceM.ShouldBeInRange(95, 105);
        result.Vehicles[1].DistanceM.ShouldBeInRange(295, 305);
        result.Vehicles[0].BatteryPct.ShouldBe(80);
    }

    [Fact]
    public async Task GetNearby_WhenVehicleLeavesAvailable_DisappearsEventually()
    {
        // Arrange
        await SeedAsync();
        await PlaceAsync("KDK-0001", North(Center, 100));
        var http = await CreateSignedInClientAsync();
        await Eventually.UntilAsync(_ => GetNearbyAsync(http, Center, 500), r => r.Vehicles.Count == 1, Ct);

        // Act: a rider reserves it.
        await ApplyAsync("KDK-0001", VehicleEventType.ReservationStart);

        // Assert
        await Eventually.UntilAsync(
            _ => GetNearbyAsync(http, Center, 500),
            r => r.Vehicles.Count == 0,
            Ct,
            because: "a reserved vehicle must leave the map");
    }

    [Fact]
    public async Task VehicleStateChangedConsumer_WhenSameEventArrivesTwice_ProcessesItOnce()
    {
        // Arrange: the vehicle is available in PostgreSQL, but Redis lost it.
        await SeedAsync();
        var vehicleId = await PlaceAsync("KDK-0001", North(Center, 100));
        await WaitUntilInIndexAsync(vehicleId);
        await FlushRedisAsync();
        var duplicate = StateChanged(vehicleId, from: "unknown", to: "available");

        // Act: the broker delivers the very same message (same EventId) twice.
        var bus = fixture.Services.GetRequiredService<IBus>();
        await bus.Publish(duplicate, Ct);
        await bus.Publish(duplicate, Ct);

        // Assert: one Inbox row, and the vehicle is back on the map exactly once.
        await Eventually.UntilAsync(
            _ => CountInboxAsync(duplicate.EventId),
            count => count == 1,
            Ct,
            because: "the consumer should record the event in its Inbox");
        var typeId = await TypeIdAsync();
        var members = await RedisAsync(db => db.SortedSetRangeByRankAsync(FleetGeoIndex.AvailableKey(typeId)));
        members.Select(m => m.ToString()).ShouldBe([vehicleId.Value.ToString("D")]);
        (await CountInboxAsync(duplicate.EventId)).ShouldBe(1);
    }

    [Fact]
    public async Task VehicleStateChangedConsumer_WhenEventIsStale_FollowsTheDatabase()
    {
        // Arrange: the vehicle was reserved after it became available, and both events have been handled.
        await SeedAsync();
        var vehicleId = await PlaceAsync("KDK-0001", North(Center, 100));
        await ApplyAsync("KDK-0001", VehicleEventType.ReservationStart);
        var http = await CreateSignedInClientAsync();
        await Eventually.UntilAsync(_ => CountAllInboxAsync(), count => count >= 2, Ct);

        // Act: an old "became available" event arrives late (out of order).
        var stale = StateChanged(vehicleId, from: "unknown", to: "available");
        await fixture.Services.GetRequiredService<IBus>().Publish(stale, Ct);
        await Eventually.UntilAsync(_ => CountInboxAsync(stale.EventId), count => count == 1, Ct);

        // Assert: the consumer re-reads the row, which says "reserved", so the vehicle stays off the map.
        (await GetNearbyAsync(http, Center, 500)).Vehicles.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rebuild_WhenRedisWasFlushed_RestoresTheMapFromPostgres()
    {
        // Arrange
        await SeedAsync();
        var vehicleId = await PlaceAsync("KDK-0001", North(Center, 100));
        await WaitUntilInIndexAsync(vehicleId);
        await FlushRedisAsync();

        // Act: what happens on every application start.
        var rebuild = fixture.Services.GetServices<IHostedService>().OfType<GeoIndexRebuildService>().Single();
        await rebuild.StartAsync(Ct);

        // Assert: immediately back, no event needed.
        var http = await CreateSignedInClientAsync();
        (await GetNearbyAsync(http, Center, 500)).Vehicles.ShouldHaveSingleItem().Id.ShouldBe(vehicleId.Value);
    }

    [Fact]
    public async Task GetNearby_WhenRedisIsUnreachable_FallsBackToPostGis()
    {
        // Arrange: Redis is empty on purpose, so a correct answer can only come from PostgreSQL.
        await SeedAsync();
        await PlaceAsync("KDK-0001", North(Center, 300));
        await PlaceAsync("KDK-0002", East(Center, 100));
        await PlaceAsync("KDK-0003", North(Center, 2_000));
        await FlushRedisAsync();

        // A second host on the same database whose Redis address points nowhere.
        await using var withoutRedis = fixture.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=200"));
        var http = withoutRedis.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await SignInAsync(withoutRedis.CreateClient()));

        // Act
        var result = await GetNearbyAsync(http, Center, 500);

        // Assert: same answer as Redis would give, from ST_DWithin + ST_Distance.
        result.Vehicles.Select(v => v.Code).ShouldBe(["KDK-0002", "KDK-0001"]);
        result.Vehicles[0].DistanceM.ShouldBeInRange(95, 105);
        result.Vehicles[0].Lat.ShouldBe(Center.Lat, tolerance: 1e-6);
    }

    [Fact]
    public async Task GetNearby_WhenRadiusIsAboveTheMaximum_Returns400()
    {
        // Arrange
        var http = await CreateSignedInClientAsync();
        var max = fixture.Services.GetRequiredService<IOptions<FleetGeoOptions>>().Value.MaxRadiusM;

        // Act
        var response = await http.GetAsync(NearbyUrl(Center, max + 1), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(FleetErrors.InvalidSearchRadius.Code);
    }

    [Fact]
    public async Task GetNearby_WhenLatitudeIsOutOfRange_Returns400()
    {
        // Arrange
        var http = await CreateSignedInClientAsync();

        // Act
        var response = await http.GetAsync("/vehicles/nearby?lat=91&lon=29", Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(FleetErrors.InvalidCoordinates.Code);
    }

    [Fact]
    public async Task GetNearby_WithoutToken_Returns401()
    {
        // Act
        var response = await fixture.CreateClient().GetAsync(NearbyUrl(Center, 500), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Seed_WhenPlacingVehicles_MakesEveryVehicleAvailableInsideTheArea()
    {
        // Arrange
        const int spreadM = 1_000;
        var options = Options.Create(new FleetSeedOptions
        {
            Enabled = true,
            VehicleCount = FleetApiFixture.SeedVehicleCount,
            VehicleCodePrefix = "KDK",
            MaxRangeM = 30_000,
            PlaceVehicles = true,
            CenterLat = Center.Lat,
            CenterLon = Center.Lon,
            SpreadM = spreadM,
        });

        // Act: twice, like two restarts; the second run must change nothing.
        await SeedWithAsync(options);
        await SeedWithAsync(options);

        // Assert
        var vehicles = await QueryAsync(db => db.Vehicles.AsNoTracking().ToListAsync(Ct));
        vehicles.Count.ShouldBe(FleetApiFixture.SeedVehicleCount);
        vehicles.ShouldAllBe(v => v.State == VehicleState.Available && v.LastLocation != null && v.BatteryPct != null);
        vehicles.ShouldAllBe(v => DistanceM(Center, v.LastLocation!.Value) <= spreadM);
        var transitions = await QueryAsync(db => db.Set<VehicleStateTransition>().AsNoTracking().ToListAsync(Ct));
        transitions.Count.ShouldBe(FleetApiFixture.SeedVehicleCount);
        transitions.ShouldAllBe(t => t.Source == FleetSeeder.SeedSource && t.EventType == VehicleEventType.Located);
    }

    // ---- Helpers ----

    private static GeoPoint North(GeoPoint from, double metres) => new(from.Lat + (metres / MetresPerDegreeLat), from.Lon);

    private static GeoPoint East(GeoPoint from, double metres) =>
        new(from.Lat, from.Lon + (metres / (MetresPerDegreeLat * Math.Cos(from.Lat * Math.PI / 180))));

    /// <summary>Equirectangular approximation; plenty for a few kilometres.</summary>
    private static double DistanceM(GeoPoint a, GeoPoint b)
    {
        var north = (b.Lat - a.Lat) * MetresPerDegreeLat;
        var east = (b.Lon - a.Lon) * MetresPerDegreeLat * Math.Cos(a.Lat * Math.PI / 180);
        return Math.Sqrt((north * north) + (east * east));
    }

    private static string NearbyUrl(GeoPoint center, int radiusM) =>
        FormattableString.Invariant($"/vehicles/nearby?lat={center.Lat}&lon={center.Lon}&radiusM={radiusM}");

    private static VehicleStateChanged StateChanged(VehicleId vehicleId, string from, string to) => new()
    {
        VehicleId = vehicleId.Value,
        From = from,
        To = to,
        EventType = "located",
        At = DateTimeOffset.UnixEpoch,
        OccurredAt = DateTimeOffset.UnixEpoch,
    };

    private static async Task<NearbyVehiclesDto> GetNearbyAsync(HttpClient http, GeoPoint center, int radiusM)
    {
        var response = await http.GetAsync(NearbyUrl(center, radiusM), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<NearbyVehiclesDto>(Ct))!;
    }

    private async Task<HttpClient> CreateSignedInClientAsync()
    {
        var http = fixture.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await SignInAsync(http));
        return http;
    }

    /// <summary>Registers a fresh rider through the Identity API and returns an access token.</summary>
    private static async Task<string> SignInAsync(HttpClient http)
    {
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery";
        (await http.PostAsJsonAsync("/auth/register", new { email, password, displayName = "Rider" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await http.PostAsJsonAsync("/auth/login", new { email, password }, Ct);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await login.Content.ReadFromJsonAsync<TokenDto>(Ct))!.AccessToken;
    }

    private async Task SeedAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(Ct);
    }

    private async Task SeedWithAsync(IOptions<FleetSeedOptions> options)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await ActivatorUtilities.CreateInstance<FleetSeeder>(scope.ServiceProvider, options).SeedAsync(Ct);
    }

    /// <summary>The device reports a position (battery 80 %); an unknown vehicle becomes available.</summary>
    private async Task<VehicleId> PlaceAsync(string code, GeoPoint location)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        var vehicle = await db.Vehicles.SingleAsync(v => v.Code == code, Ct);
        vehicle.ReportLocation(location, batteryPct: 80, DateTimeOffset.UtcNow, Source).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
        return vehicle.Id;
    }

    private async Task ApplyAsync(string code, VehicleEventType eventType)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        var vehicle = await db.Vehicles.SingleAsync(v => v.Code == code, Ct);
        vehicle.Apply(eventType, DateTimeOffset.UtcNow, Source).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private async Task<VehicleTypeId> TypeIdAsync() =>
        await QueryAsync(db => db.VehicleTypes.AsNoTracking().Select(t => t.Id).SingleAsync(Ct));

    private async Task WaitUntilInIndexAsync(VehicleId vehicleId) =>
        await Eventually.UntilAsync(
            _ => RedisAsync(db => db.KeyExistsAsync(FleetGeoIndex.VehicleKey(vehicleId))),
            exists => exists,
            Ct,
            because: "the consumer should put the vehicle on the map");

    private Task<int> CountInboxAsync(Guid eventId) =>
        QueryAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == eventId, Ct));

    private Task<int> CountAllInboxAsync() => QueryAsync(db => db.Set<InboxMessage>().CountAsync(Ct));

    private async Task FlushRedisAsync()
    {
        var redis = fixture.Services.GetRequiredService<IConnectionMultiplexer>();
        foreach (var server in redis.GetServers())
        {
            await server.FlushDatabaseAsync();
        }
    }

    private async Task<T> RedisAsync<T>(Func<IDatabase, Task<T>> command) =>
        await command(fixture.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase());

    private async Task<T> QueryAsync<T>(Func<FleetDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }

    private sealed record TokenDto(string AccessToken);
}
