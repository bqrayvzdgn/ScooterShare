using System.Text;
using System.Text.Json.Nodes;
using ScooterShare.Modules.Zones.Import;
using ScooterShare.Modules.Zones.Seeding;

namespace ScooterShare.Modules.Zones.Tests.Import;

/// <summary>Reading a GBFS v3.0 <c>geofencing_zones.json</c> (ARCHITECTURE.md §6) and refusing broken ones.</summary>
[Trait("Category", "Unit")]
public sealed class GbfsGeofencingParserTests
{
    [Fact]
    public async Task Parse_WhenSampleFile_ReadsZonesAndRulesInFileOrder()
    {
        // Arrange
        var file = await ZonesSeedService.ReadSampleAsync(TestContext.Current.CancellationToken);

        // Act
        var result = GbfsGeofencingParser.Parse(file);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        var zones = result.Value.Zones;
        zones.Select(z => z.Zone.Priority).ShouldBe([0, 1, 2, 3]);
        zones[0].Zone.Name.ShouldBe("Kadıköy Rıhtım yaya bölgesi");
        zones[0].Zone.NameLanguage.ShouldBe("tr");
        zones[0].Zone.Rules.ShouldHaveSingleItem().RideThroughAllowed.ShouldBeFalse();
        zones[1].Zone.Rules[0].MaximumSpeedKph.ShouldBe(10);
        zones.ShouldAllBe(z => z.Area.SRID == GbfsGeofencingParser.Wgs84);
        result.Value.GlobalRules.ShouldHaveSingleItem().RideEndAllowed.ShouldBeFalse();
    }

    [Fact]
    public void Parse_WhenPositionsAreLongitudeFirst_StoresLongitudeAsX()
    {
        // Act: GeoJSON writes [lon, lat]; NetTopologySuite/PostGIS use X = lon, Y = lat
        var result = GbfsGeofencingParser.Parse(Feed());

        // Assert
        var outline = result.Value.Zones[0].Area.Coordinates[0];
        outline.X.ShouldBe(29.02);
        outline.Y.ShouldBe(40.99);
    }

    [Fact]
    public void Parse_WhenAZoneHasSeveralRules_KeepsTheirOrder()
    {
        // Arrange: GBFS — "the earlier rule takes precedence"
        var typeId = Guid.CreateVersion7();
        var feed = Feed(zoneRules: new JsonArray(
            Rule(maxKph: 5, typeIds: [typeId]),
            Rule(maxKph: 20)));

        // Act
        var rules = GbfsGeofencingParser.Parse(feed).Value.Zones[0].Zone.Rules;

        // Assert
        rules.Select(r => r.Position).ShouldBe([0, 1]);
        rules[0].VehicleTypeIds.ShouldBe([typeId]);
        rules[0].MaximumSpeedKph.ShouldBe(5);
        rules[1].VehicleTypeIds.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_WhenNameIsMissing_UsesAPlaceholderAndUndeterminedLanguage()
    {
        // Arrange: name is OPTIONAL in GBFS v3.0
        var feed = Feed(mutate: f => f["data"]!["geofencing_zones"]!["features"]![0]!["properties"]!.AsObject().Remove("name"));

        // Act
        var zone = GbfsGeofencingParser.Parse(feed).Value.Zones[0].Zone;

        // Assert
        zone.Name.ShouldBe("zone-1");
        zone.NameLanguage.ShouldBe(GbfsGeofencingParser.UndeterminedLanguage);
    }

    [Theory]
    [MemberData(nameof(BrokenFeeds))]
    public void Parse_WhenFeedIsBroken_RejectsTheWholeFile(string because, string json, string expectedCode)
    {
        // Act
        var result = GbfsGeofencingParser.Parse(Encoding.UTF8.GetBytes(json));

        // Assert
        result.IsFailure.ShouldBeTrue(because);
        result.Error!.Code.ShouldBe(expectedCode, because);
    }

    public static TheoryData<string, string, string> BrokenFeeds() => new()
    {
        { "not JSON", "{ nope", "zones.invalid_feed" },
        { "GBFS 2.x", Json(Feed(mutate: f => f["version"] = "2.3")), "zones.invalid_feed" },
        { "a Polygon instead of a MultiPolygon", Json(Feed(mutate: f => Geometry(f)["type"] = "Polygon")), "zones.invalid_geometry" },
        { "an open ring", Json(Feed(ring: [[29.02, 40.99], [29.03, 40.99], [29.03, 41.0], [29.02, 41.0], [29.02, 41.01]])), "zones.invalid_geometry" },
        { "a self-intersecting bow tie", Json(Feed(ring: [[29.02, 40.99], [29.03, 41.0], [29.03, 40.99], [29.02, 41.0], [29.02, 40.99]])), "zones.invalid_geometry" },
        { "latitude first", Json(Feed(ring: [[40.99, 29.02], [40.99, 129.03], [41.0, 129.03], [41.0, 29.02], [40.99, 29.02]])), "zones.invalid_geometry" },
        { "no global_rules", Json(Feed(mutate: f => f["data"]!.AsObject().Remove("global_rules"))), "zones.invalid_feed" },
        { "global_rules only for one type", Json(Feed(globalRules: new JsonArray(Rule(typeIds: [Guid.CreateVersion7()])))), "zones.invalid_feed" },
        { "a rule without ride_end_allowed", Json(Feed(zoneRules: new JsonArray(Rule(mutate: r => r.Remove("ride_end_allowed"))))), "zones.invalid_feed" },
        { "a vehicle type id that is not ours", Json(Feed(zoneRules: new JsonArray(Rule(rawTypeIds: ["scooter"])))), "zones.invalid_feed" },
        { "a negative speed", Json(Feed(zoneRules: new JsonArray(Rule(maxKph: -1)))), "zones.invalid_feed" },
        { "start after end", Json(Feed(mutate: f => { Properties(f)["start"] = "2027-01-02T00:00:00Z"; Properties(f)["end"] = "2027-01-01T00:00:00Z"; })), "zones.invalid_feed" },
    };

    private static readonly double[][] Square = [[29.02, 40.99], [29.03, 40.99], [29.03, 41.0], [29.02, 41.0], [29.02, 40.99]];

    /// <summary>A minimal valid feed with one square zone; each argument changes one thing.</summary>
    private static byte[] Feed(double[][]? ring = null, JsonArray? zoneRules = null, JsonArray? globalRules = null, Action<JsonObject>? mutate = null)
    {
        var coordinates = new JsonArray(new JsonArray(new JsonArray([.. (ring ?? Square).Select(p => (JsonNode)new JsonArray(p[0], p[1]))])));
        var feed = new JsonObject
        {
            ["last_updated"] = "2026-12-06T00:00:00+03:00",
            ["ttl"] = 60,
            ["version"] = "3.0",
            ["data"] = new JsonObject
            {
                ["geofencing_zones"] = new JsonObject
                {
                    ["type"] = "FeatureCollection",
                    ["features"] = new JsonArray(new JsonObject
                    {
                        ["type"] = "Feature",
                        ["geometry"] = new JsonObject { ["type"] = "MultiPolygon", ["coordinates"] = coordinates },
                        ["properties"] = new JsonObject
                        {
                            ["name"] = new JsonArray(new JsonObject { ["text"] = "Test", ["language"] = "en" }),
                            ["rules"] = zoneRules ?? new JsonArray(Rule()),
                        },
                    }),
                },
                ["global_rules"] = globalRules ?? new JsonArray(Rule()),
            },
        };
        mutate?.Invoke(feed);
        return Encoding.UTF8.GetBytes(feed.ToJsonString());
    }

    private static JsonObject Rule(int? maxKph = null, Guid[]? typeIds = null, string[]? rawTypeIds = null, Action<JsonObject>? mutate = null)
    {
        var rule = new JsonObject
        {
            ["ride_start_allowed"] = true,
            ["ride_end_allowed"] = true,
            ["ride_through_allowed"] = true,
        };
        if (maxKph is not null)
        {
            rule["maximum_speed_kph"] = maxKph;
        }

        var ids = rawTypeIds ?? typeIds?.Select(t => t.ToString()).ToArray();
        if (ids is not null)
        {
            rule["vehicle_type_ids"] = new JsonArray([.. ids.Select(i => (JsonNode)i)]);
        }

        mutate?.Invoke(rule);
        return rule;
    }

    private static JsonObject Geometry(JsonObject feed) => feed["data"]!["geofencing_zones"]!["features"]![0]!["geometry"]!.AsObject();

    private static JsonObject Properties(JsonObject feed) => feed["data"]!["geofencing_zones"]!["features"]![0]!["properties"]!.AsObject();

    private static string Json(byte[] utf8) => Encoding.UTF8.GetString(utf8);
}
