using System.Globalization;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Valid;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Zones.Domain;

namespace ScooterShare.Modules.Zones.Import;

/// <summary>A zone from the feed together with its polygon.</summary>
internal sealed record ParsedZone(Zone Zone, MultiPolygon Area);

/// <summary>Everything a GBFS <c>geofencing_zones.json</c> says, checked and in file order.</summary>
internal sealed record GeofencingFeed(IReadOnlyList<ParsedZone> Zones, IReadOnlyList<GeofencingRule> GlobalRules);

/// <summary>
/// Reads and checks a GBFS v3.0 <c>geofencing_zones.json</c> (ARCHITECTURE.md §6). The whole file is rejected at the
/// first problem, with a message that says where it is; nothing half-read ever reaches the database.
/// </summary>
/// <remarks>
/// GeoJSON (RFC 7946) writes every position as <c>[longitude, latitude]</c>, the opposite of how people say it. In
/// NetTopologySuite and PostGIS <c>X</c> is the longitude and <c>Y</c> the latitude, so the two map one to one;
/// SRID 4326 says "degrees on the WGS 84 globe", the system GPS uses.
/// </remarks>
internal static class GbfsGeofencingParser
{
    /// <summary>SRID 4326 = WGS 84 longitude/latitude in degrees.</summary>
    public const int Wgs84 = 4326;

    /// <summary>Used when a zone has no <c>name</c> (optional in GBFS v3.0): BCP 47 "undetermined".</summary>
    public const string UndeterminedLanguage = "und";

    private const string SupportedMajorVersion = "3.";
    private const int MinRingPositions = 4;

    private static readonly GeometryFactory Factory = new(new PrecisionModel(), Wgs84);

    public static Result<GeofencingFeed> Parse(ReadOnlySpan<byte> utf8Json)
    {
        GbfsFeedDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(utf8Json, GbfsJsonContext.Default.GbfsFeedDocument);
        }
        catch (JsonException ex)
        {
            return ZonesErrors.InvalidFeed($"Not a GBFS geofencing_zones.json: {ex.Message}");
        }

        if (document?.Version is null || !document.Version.StartsWith(SupportedMajorVersion, StringComparison.Ordinal))
        {
            return ZonesErrors.InvalidFeed($"Only GBFS 3.x is supported (version: '{document?.Version}').");
        }

        var collection = document.Data?.GeofencingZones;
        if (collection is not { Type: "FeatureCollection", Features: not null })
        {
            return ZonesErrors.InvalidFeed("data.geofencing_zones must be a GeoJSON FeatureCollection with features.");
        }

        var globalRules = ParseGlobalRules(document.Data!.GlobalRules);
        if (globalRules.IsFailure)
        {
            return globalRules.Error!;
        }

        var zones = new List<ParsedZone>(collection.Features.Count);
        for (var index = 0; index < collection.Features.Count; index++)
        {
            var zone = ParseFeature(collection.Features[index], index);
            if (zone.IsFailure)
            {
                return zone.Error!;
            }

            zones.Add(zone.Value);
        }

        return new GeofencingFeed(zones, globalRules.Value);
    }

    private static Result<IReadOnlyList<GeofencingRule>> ParseGlobalRules(List<GbfsRule>? rules)
    {
        // GBFS: global_rules must cover every vehicle type in the feed. Zones does not know the vehicle types, so the
        // checkable form is "at least one rule without vehicle_type_ids".
        if (rules is null || rules.Count == 0)
        {
            return ZonesErrors.InvalidFeed("data.global_rules is required and must not be empty.");
        }

        var parsed = ParseRules(rules, "global_rules");
        if (parsed.IsFailure)
        {
            return parsed;
        }

        return parsed.Value.Any(r => r.AppliesToAllTypes)
            ? parsed
            : ZonesErrors.InvalidFeed("data.global_rules must contain a rule for all vehicle types (one without vehicle_type_ids).");
    }

    private static Result<ParsedZone> ParseFeature(GbfsFeature feature, int index)
    {
        var where = string.Create(CultureInfo.InvariantCulture, $"Feature {index}");
        if (feature is not { Type: "Feature", Geometry: not null })
        {
            return ZonesErrors.InvalidFeed($"{where}: must be a GeoJSON Feature with a geometry.");
        }

        var area = ParseMultiPolygon(feature.Geometry, where);
        if (area.IsFailure)
        {
            return area.Error!;
        }

        var properties = feature.Properties;
        var rules = ParseRules(properties?.Rules ?? [], $"{where} rules");
        if (rules.IsFailure)
        {
            return rules.Error!;
        }

        var name = properties?.Name?.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n.Text));
        var zone = Zone.Create(
            name?.Text ?? string.Create(CultureInfo.InvariantCulture, $"zone-{index + 1}"),
            name?.Language ?? UndeterminedLanguage,
            priority: index,
            properties?.Start,
            properties?.End,
            rules.Value);
        if (zone.IsFailure)
        {
            return ZonesErrors.InvalidFeed($"{where}: {zone.Error!.Message}");
        }

        return new ParsedZone(zone.Value, area.Value);
    }

    private static Result<IReadOnlyList<GeofencingRule>> ParseRules(List<GbfsRule> rules, string where)
    {
        var parsed = new List<GeofencingRule>(rules.Count);
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            var at = string.Create(CultureInfo.InvariantCulture, $"{where}[{i}]");
            if (rule.RideStartAllowed is not { } start || rule.RideEndAllowed is not { } end || rule.RideThroughAllowed is not { } through)
            {
                return ZonesErrors.InvalidFeed($"{at}: ride_start_allowed, ride_end_allowed and ride_through_allowed are required.");
            }

            if (rule.MaximumSpeedKph is < 0)
            {
                return ZonesErrors.InvalidFeed($"{at}: maximum_speed_kph must not be negative.");
            }

            var typeIds = new List<Guid>();
            foreach (var raw in rule.VehicleTypeIds ?? [])
            {
                if (!Guid.TryParse(raw, out var typeId))
                {
                    return ZonesErrors.InvalidFeed($"{at}: vehicle type id '{raw}' is not one of ours (a UUID).");
                }

                typeIds.Add(typeId);
            }

            parsed.Add(new GeofencingRule(typeIds, start, end, through, rule.MaximumSpeedKph, rule.StationParking ?? false));
        }

        return parsed;
    }

    /// <summary>
    /// GeoJSON MultiPolygon: <c>[ polygon [ ring [ position [lon, lat] ] ] ]</c>. The first ring of a polygon is its
    /// outline, any further rings are holes. Every ring is closed: the last position repeats the first.
    /// </summary>
    private static Result<MultiPolygon> ParseMultiPolygon(GbfsGeometry geometry, string where)
    {
        if (geometry.Type != "MultiPolygon")
        {
            return ZonesErrors.InvalidGeometry($"{where}: GBFS zones must be a MultiPolygon, not '{geometry.Type}'.");
        }

        if (geometry.Coordinates.ValueKind != JsonValueKind.Array || geometry.Coordinates.GetArrayLength() == 0)
        {
            return ZonesErrors.InvalidGeometry($"{where}: a MultiPolygon needs at least one polygon.");
        }

        var polygons = new List<Polygon>();
        foreach (var polygonJson in geometry.Coordinates.EnumerateArray())
        {
            if (polygonJson.ValueKind != JsonValueKind.Array || polygonJson.GetArrayLength() == 0)
            {
                return ZonesErrors.InvalidGeometry($"{where}: a polygon needs at least an outer ring.");
            }

            var rings = new List<LinearRing>();
            foreach (var ringJson in polygonJson.EnumerateArray())
            {
                var ring = ParseRing(ringJson, where);
                if (ring.IsFailure)
                {
                    return ring.Error!;
                }

                rings.Add(ring.Value);
            }

            polygons.Add(Factory.CreatePolygon(rings[0], [.. rings.Skip(1)]));
        }

        var multiPolygon = Factory.CreateMultiPolygon([.. polygons]);

        // Self-intersecting outlines, holes outside their polygon, overlapping polygons: PostGIS would store them, but
        // "is this point inside?" has no reliable answer for them.
        var validation = new IsValidOp(multiPolygon).ValidationError;
        return validation is null
            ? multiPolygon
            : ZonesErrors.InvalidGeometry($"{where}: {validation.Message} near ({validation.Coordinate?.Y}, {validation.Coordinate?.X}).");
    }

    private static Result<LinearRing> ParseRing(JsonElement ringJson, string where)
    {
        if (ringJson.ValueKind != JsonValueKind.Array || ringJson.GetArrayLength() < MinRingPositions)
        {
            return ZonesErrors.InvalidGeometry($"{where}: every ring needs at least {MinRingPositions} positions.");
        }

        var coordinates = new List<Coordinate>();
        foreach (var position in ringJson.EnumerateArray())
        {
            if (position.ValueKind != JsonValueKind.Array
                || position.GetArrayLength() < 2
                || !position[0].TryGetDouble(out var lon)
                || !position[1].TryGetDouble(out var lat))
            {
                return ZonesErrors.InvalidGeometry($"{where}: every position must be [longitude, latitude].");
            }

            if (lon is < -180 or > 180 || lat is < -90 or > 90)
            {
                return ZonesErrors.InvalidGeometry($"{where}: position [{lon}, {lat}] is outside [-180..180, -90..90]; is it [longitude, latitude]?");
            }

            coordinates.Add(new Coordinate(x: lon, y: lat));
        }

        if (!coordinates[0].Equals2D(coordinates[^1]))
        {
            return ZonesErrors.InvalidGeometry($"{where}: a ring must be closed (its last position repeats the first).");
        }

        return Factory.CreateLinearRing([.. coordinates]);
    }
}
