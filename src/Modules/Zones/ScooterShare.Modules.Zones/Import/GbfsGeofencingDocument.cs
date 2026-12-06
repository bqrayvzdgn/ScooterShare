using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScooterShare.Modules.Zones.Import;

// The wire shape of a GBFS v3.0 geofencing_zones.json, exactly as the spec names it (snake_case). Everything is
// nullable on purpose: GbfsGeofencingParser checks presence itself, so a missing field becomes a readable error
// ("feature 2: rule 0 has no ride_end_allowed") instead of a JsonException.

internal sealed record GbfsFeedDocument(DateTimeOffset? LastUpdated, int? Ttl, string? Version, GbfsGeofencingData? Data);

internal sealed record GbfsGeofencingData(GbfsFeatureCollection? GeofencingZones, List<GbfsRule>? GlobalRules);

internal sealed record GbfsFeatureCollection(string? Type, List<GbfsFeature>? Features);

internal sealed record GbfsFeature(string? Type, GbfsGeometry? Geometry, GbfsZoneProperties? Properties);

/// <summary>GeoJSON geometry. <c>coordinates</c> stays raw: its nesting depends on <c>type</c>.</summary>
internal sealed record GbfsGeometry(string? Type, JsonElement Coordinates);

internal sealed record GbfsZoneProperties(List<GbfsLocalizedString>? Name, DateTimeOffset? Start, DateTimeOffset? End, List<GbfsRule>? Rules);

/// <summary>GBFS v3 Localized String: <c>{"text": "...", "language": "tr"}</c>.</summary>
internal sealed record GbfsLocalizedString(string? Text, string? Language);

internal sealed record GbfsRule(
    List<string>? VehicleTypeIds,
    bool? RideStartAllowed,
    bool? RideEndAllowed,
    bool? RideThroughAllowed,
    int? MaximumSpeedKph,
    bool? StationParking);

/// <summary>Compile-time generated reader for the feed (no reflection), with GBFS's snake_case names.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(GbfsFeedDocument))]
internal sealed partial class GbfsJsonContext : JsonSerializerContext;
