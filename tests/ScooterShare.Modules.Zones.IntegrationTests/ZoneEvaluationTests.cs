using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Zones.Contracts;
using ScooterShare.Modules.Zones.Import;
using ScooterShare.Modules.Zones.Seeding;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Zones.IntegrationTests;

/// <summary>
/// Step 3.2's done criterion: boundaries and overlaps against real PostGIS, using the sample Kadıköy zones
/// (ARCHITECTURE.md §6, §9.3). Points are placed a given number of metres from a zone edge.
/// </summary>
[Collection(ZonesApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class ZoneEvaluationTests(ZonesApiFixture fixture) : IAsyncLifetime
{
    // Edges of the sample zones (Seeding/kadikoy-geofencing-zones.json).
    private const double ServiceAreaSouthLat = 40.9700;
    private const double RihtimWestLon = 29.0215;
    private const double RihtimMidLat = 40.9925;

    private const string Rihtim = "Kadıköy Rıhtım yaya bölgesi";
    private const string ServiceArea = "Kadıköy hizmet alanı";

    private static readonly VehicleTypeId Scooter = VehicleTypeId.New();

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "zones");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _reset.ResetAsync(Ct);
        await ImportAsync(await ZonesSeedService.ReadSampleAsync(Ct));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(40.9925, 29.0235, Rihtim, null)] // Rıhtım lies inside the service area: the earlier zone wins
    [InlineData(40.9800, 29.0250, "Moda sahil yavaş bölge", 10)]
    [InlineData(41.0000, 29.0450, ServiceArea, 25)]
    public async Task Evaluate_WhenZonesOverlap_UsesTheEarlierZone(double lat, double lon, string expectedZone, int? expectedKph)
    {
        // Act
        var result = await EvaluateAsync(new GeoPoint(lat, lon), accuracyM: 0);

        // Assert
        result.Source.ShouldBe(ZoneRuleSource.Zone);
        result.ZoneName.ShouldBe(expectedZone);
        result.MaximumSpeedKph.ShouldBe(expectedKph);
    }

    [Fact]
    public async Task Evaluate_WhenPointIsExactlyOnTheEdge_CountsAsInside()
    {
        // Act: ST_Covers includes the boundary (ST_Contains would not)
        var result = await EvaluateAsync(new GeoPoint(RihtimMidLat, RihtimWestLon), accuracyM: 0);

        // Assert
        result.ZoneName.ShouldBe(Rihtim);
        result.RideStartAllowed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(10, 12, true)] // the allowed area is within the GPS error
    [InlineData(10, 5, false)] // it is not
    [InlineData(20, 50, false)] // 50 m accuracy is capped at 15 m
    public async Task Evaluate_WhenJustOutsideTheServiceArea_ForgivesGpsErrorForEndingOnly(double metresOutside, double accuracyM, bool expectEnd)
    {
        // Arrange
        var point = new GeoPoint(ServiceAreaSouthLat - Degrees.North(metresOutside), 29.0300);

        // Act
        var result = await EvaluateAsync(point, accuracyM);

        // Assert
        result.Source.ShouldBe(ZoneRuleSource.Global);
        result.RideEndAllowed.ShouldBe(expectEnd);
        result.RideStartAllowed.ShouldBeFalse("only ending gets the tolerance (§9.3)");
        result.EndToleranceM.ShouldBe(Math.Min(accuracyM, 15));
    }

    [Theory]
    [InlineData(5, true)] // within the tolerance of the edge: the service area next door is reachable
    [InlineData(100, false)] // well inside: every point of the circle is still Rıhtım
    public async Task Evaluate_WhenInsideANoParkingZone_AllowsEndingOnlyNearItsEdge(double metresInside, bool expectEnd)
    {
        // Arrange
        var point = new GeoPoint(RihtimMidLat, RihtimWestLon + Degrees.East(metresInside, RihtimMidLat));

        // Act
        var result = await EvaluateAsync(point, accuracyM: 12);

        // Assert
        result.ZoneName.ShouldBe(Rihtim);
        result.RideEndAllowed.ShouldBe(expectEnd);
        result.RideStartAllowed.ShouldBeFalse();
        result.RideThroughAllowed.ShouldBeFalse();
    }

    [Fact]
    public async Task Evaluate_WhenAZoneHasARuleForOneType_OtherTypesGetTheGeneralRule()
    {
        // Arrange: Moda gets a 6 km/h rule for one type, ahead of its general 10 km/h rule
        var bike = VehicleTypeId.New();
        var feed = JsonNode.Parse(await ZonesSeedService.ReadSampleAsync(Ct))!.AsObject();
        feed["data"]!["geofencing_zones"]!["features"]![1]!["properties"]!["rules"]!.AsArray().Insert(0, new JsonObject
        {
            ["vehicle_type_ids"] = new JsonArray(bike.Value.ToString()),
            ["ride_start_allowed"] = true,
            ["ride_end_allowed"] = true,
            ["ride_through_allowed"] = true,
            ["maximum_speed_kph"] = 6,
        });
        await ImportAsync(Encoding.UTF8.GetBytes(feed.ToJsonString()));
        var moda = new GeoPoint(40.9800, 29.0250);

        // Act
        var forBike = await EvaluateAsync(moda, 0, bike);
        var forScooter = await EvaluateAsync(moda, 0, Scooter);

        // Assert
        forBike.MaximumSpeedKph.ShouldBe(6);
        forScooter.MaximumSpeedKph.ShouldBe(10);
    }

    [Fact]
    public async Task Evaluate_WhenNothingIsImported_AllowsEverything()
    {
        // Arrange
        await _reset.ResetAsync(Ct);

        // Act
        var result = await EvaluateAsync(new GeoPoint(40.9925, 29.0235), accuracyM: 0);

        // Assert
        result.Source.ShouldBe(ZoneRuleSource.NotConfigured);
        result.RideStartAllowed.ShouldBeTrue();
        result.RideEndAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task GetEvaluate_WhenSignedIn_ReturnsTheRuleWithSnakeCaseSource()
    {
        // Arrange
        var http = await CreateSignedInClientAsync();

        // Act
        var response = await http.GetAsync(EvaluateUrl(40.9925, 29.0235, "8"), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("source").GetString().ShouldBe("zone");
        body.RootElement.GetProperty("zoneName").GetString().ShouldBe(Rihtim);
        body.RootElement.GetProperty("rideEndAllowed").GetBoolean().ShouldBeFalse();
        body.RootElement.GetProperty("endToleranceM").GetDouble().ShouldBe(8);
    }

    [Theory]
    [InlineData(40.9925, 29.0235, "-1", "zones.invalid_accuracy")]
    [InlineData(95, 29.0235, "5", "zones.invalid_coordinates")]
    public async Task GetEvaluate_WhenInputIsInvalid_ReturnsBadRequest(double lat, double lon, string accuracyM, string expectedType)
    {
        // Arrange
        var http = await CreateSignedInClientAsync();

        // Act
        var response = await http.GetAsync(EvaluateUrl(lat, lon, accuracyM), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(expectedType);
    }

    [Fact]
    public async Task GetEvaluate_WhenNotSignedIn_ReturnsUnauthorized()
    {
        // Act
        var response = await fixture.CreateClient().GetAsync(EvaluateUrl(40.9925, 29.0235, "5"), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static string EvaluateUrl(double lat, double lon, string accuracyM) =>
        FormattableString.Invariant($"/zones/evaluate?lat={lat}&lon={lon}&accuracyM={accuracyM}&vehicleTypeId={Scooter.Value}");

    private Task<ZoneRuleEvaluation> EvaluateAsync(GeoPoint point, double accuracyM) => EvaluateAsync(point, accuracyM, Scooter);

    private async Task<ZoneRuleEvaluation> EvaluateAsync(GeoPoint point, double accuracyM, VehicleTypeId type)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IZonesModuleApi>().EvaluateAsync(point, accuracyM, type, Ct);
    }

    private async Task ImportAsync(byte[] file)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ZoneImporter>().ImportAsync(file, Ct);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
    }

    private async Task<HttpClient> CreateSignedInClientAsync()
    {
        var http = fixture.CreateClient();
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery";
        (await http.PostAsJsonAsync("/auth/register", new { email, password, displayName = "Rider" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await http.PostAsJsonAsync("/auth/login", new { email, password }, Ct);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<TokenDto>(Ct))!.AccessToken;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private sealed record TokenDto(string AccessToken);

    /// <summary>Metres to degrees near Istanbul; good to a few centimetres over the tens of metres used here.</summary>
    private static class Degrees
    {
        private const double MetresPerDegreeLat = 111_045;

        public static double North(double metres) => metres / MetresPerDegreeLat;

        public static double East(double metres, double atLat) => metres / (MetresPerDegreeLat * Math.Cos(atLat * Math.PI / 180));
    }
}
