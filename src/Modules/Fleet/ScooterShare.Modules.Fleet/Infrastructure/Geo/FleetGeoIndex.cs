using System.Globalization;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Contracts;
using StackExchange.Redis;

namespace ScooterShare.Modules.Fleet.Infrastructure.Geo;

/// <summary>
/// The Redis copy of "where are the available vehicles?" (ARCHITECTURE.md §12). It is derived data: PostgreSQL is
/// the source of truth and <see cref="RebuildAsync"/> can recreate every key from it.
/// </summary>
/// <remarks>
/// Redis GEO in one paragraph: a GEO set is a sorted set whose score is the member's position encoded as a
/// 52-bit geohash. <c>GEOADD key lon lat member</c> stores a point (note: longitude first, like NTS),
/// <c>GEOSEARCH key FROMLONLAT lon lat BYRADIUS 500 m ASC COUNT 50</c> returns the members inside the circle,
/// closest first, with their distance. Removing a point is a plain sorted-set <c>ZREM</c>. One set per vehicle
/// type keeps a "scooters only" search from scanning other types.
/// <list type="bullet">
/// <item><c>fleet:geo:available:{vehicleTypeId}</c> — GEO set of available vehicles.</item>
/// <item><c>fleet:vehicle:{vehicleId}</c> — hash with the listing fields (<c>code</c>, <c>battery_pct</c>).</item>
/// <item><c>fleet:geo:type_ids</c> — set of type ids that have a GEO set, so a search without a type knows which
/// sets to read.</item>
/// </list>
/// <para>StackExchange.Redis commands take no <see cref="CancellationToken"/>; <c>WaitAsync</c> lets the caller
/// stop waiting for them, though a command already sent still runs on the server.</para>
/// </remarks>
internal sealed class FleetGeoIndex(IConnectionMultiplexer redis)
{
    public const string TypeIdsKey = "fleet:geo:type_ids";

    private const string CodeField = "code";
    private const string BatteryField = "battery_pct";
    private const string RebuildSuffix = ":rebuild";

    public static string AvailableKey(VehicleTypeId typeId) => $"fleet:geo:available:{typeId.Value:D}";

    public static string VehicleKey(VehicleId vehicleId) => $"fleet:vehicle:{vehicleId.Value:D}";

    /// <summary>Puts an available vehicle on the map (or moves it). Idempotent: running it twice changes nothing.</summary>
    public async Task AddAsync(VehicleGeoEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        // MULTI/EXEC: the three writes are applied together, so a search never sees the point without its hash.
        var transaction = redis.GetDatabase().CreateTransaction();
        var writes = new List<Task>
        {
            transaction.GeoAddAsync(AvailableKey(entry.VehicleTypeId), ToGeoEntry(entry)),
            transaction.HashSetAsync(VehicleKey(entry.VehicleId), ToHashEntries(entry)),
            transaction.SetAddAsync(TypeIdsKey, TypeMember(entry.VehicleTypeId)),
        };
        await transaction.ExecuteAsync().WaitAsync(cancellationToken);
        await Task.WhenAll(writes).WaitAsync(cancellationToken);
    }

    /// <summary>Takes a vehicle off the map. Idempotent: removing a vehicle that is not there is a no-op.</summary>
    public async Task RemoveAsync(VehicleId vehicleId, VehicleTypeId typeId, CancellationToken cancellationToken)
    {
        var transaction = redis.GetDatabase().CreateTransaction();
        var writes = new List<Task>
        {
            transaction.SortedSetRemoveAsync(AvailableKey(typeId), Member(vehicleId)),
            transaction.KeyDeleteAsync(VehicleKey(vehicleId)),
        };
        await transaction.ExecuteAsync().WaitAsync(cancellationToken);
        await Task.WhenAll(writes).WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Replaces the whole index with <paramref name="availableVehicles"/>. Each set is built under a temporary key
    /// and swapped in with <c>RENAME</c>, which is atomic: a search sees either the old set or the new one, never a
    /// half-built or empty one.
    /// </summary>
    public async Task RebuildAsync(IReadOnlyCollection<VehicleGeoEntry> availableVehicles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(availableVehicles);
        var db = redis.GetDatabase();

        var byType = availableVehicles.GroupBy(v => v.VehicleTypeId).ToList();
        var previousTypes = (await db.SetMembersAsync(TypeIdsKey).WaitAsync(cancellationToken)).Select(m => m.ToString()).ToHashSet(StringComparer.Ordinal);

        foreach (var group in byType)
        {
            var key = AvailableKey(group.Key);
            await db.KeyDeleteAsync(key + RebuildSuffix).WaitAsync(cancellationToken);
            await db.GeoAddAsync(key + RebuildSuffix, group.Select(ToGeoEntry).ToArray()).WaitAsync(cancellationToken);
            await db.KeyRenameAsync(key + RebuildSuffix, key).WaitAsync(cancellationToken);

            var batch = db.CreateBatch();
            var writes = group.Select(v => batch.HashSetAsync(VehicleKey(v.VehicleId), ToHashEntries(v))).ToList();
            batch.Execute();
            await Task.WhenAll(writes).WaitAsync(cancellationToken);
        }

        // A type that no longer has any available vehicle must not keep its old set.
        var currentTypes = byType.Select(g => TypeMember(g.Key)).ToHashSet(StringComparer.Ordinal);
        foreach (var staleType in previousTypes.Except(currentTypes))
        {
            await db.KeyDeleteAsync($"fleet:geo:available:{staleType}").WaitAsync(cancellationToken);
        }

        if (currentTypes.Count == 0)
        {
            await db.KeyDeleteAsync(TypeIdsKey).WaitAsync(cancellationToken);
            return;
        }

        await db.KeyDeleteAsync(TypeIdsKey + RebuildSuffix).WaitAsync(cancellationToken);
        await db.SetAddAsync(TypeIdsKey + RebuildSuffix, currentTypes.Select(t => (RedisValue)t).ToArray()).WaitAsync(cancellationToken);
        await db.KeyRenameAsync(TypeIdsKey + RebuildSuffix, TypeIdsKey).WaitAsync(cancellationToken);
    }

    /// <summary>Available vehicles within <paramref name="radiusM"/> metres, closest first, at most <paramref name="maxResults"/>.</summary>
    public async Task<IReadOnlyList<NearbyVehicle>> SearchAsync(GeoPoint center, int radiusM, VehicleTypeId? typeId, int maxResults, CancellationToken cancellationToken)
    {
        var db = redis.GetDatabase();
        var typeIds = typeId is { } onlyType
            ? [onlyType]
            : (await db.SetMembersAsync(TypeIdsKey).WaitAsync(cancellationToken)).Select(m => new VehicleTypeId(Guid.Parse(m.ToString()))).ToList();

        var shape = new GeoSearchCircle(radiusM, GeoUnit.Meters);
        var searches = typeIds.Select(async type =>
        {
            var hits = await db.GeoSearchAsync(
                AvailableKey(type), center.Lon, center.Lat, shape, maxResults, demandClosest: true, Order.Ascending,
                GeoRadiusOptions.WithCoordinates | GeoRadiusOptions.WithDistance).WaitAsync(cancellationToken);
            return hits.Select(hit => (Type: type, Hit: hit));
        });

        // Each set is already sorted; merge them and keep the closest overall.
        var closest = (await Task.WhenAll(searches).WaitAsync(cancellationToken))
            .SelectMany(hits => hits)
            .OrderBy(x => x.Hit.Distance)
            .Take(maxResults)
            .ToList();

        var details = await Task.WhenAll(closest.Select(x =>
            db.HashGetAsync(VehicleKey(ParseMember(x.Hit.Member)), [CodeField, BatteryField]))).WaitAsync(cancellationToken);

        var result = new List<NearbyVehicle>(closest.Count);
        for (var i = 0; i < closest.Count; i++)
        {
            var (type, hit) = closest[i];
            var code = details[i][0];
            if (code.IsNull || hit.Position is not { } position || hit.Distance is not { } distance)
            {
                // Removed between the GEOSEARCH and the HMGET: it is no longer available, so leave it out.
                continue;
            }

            var battery = details[i][1];
            result.Add(new NearbyVehicle(
                ParseMember(hit.Member),
                type,
                code.ToString(),
                battery.IsNull ? null : (int)battery,
                new GeoPoint(position.Latitude, position.Longitude),
                distance));
        }

        return result;
    }

    private static GeoEntry ToGeoEntry(VehicleGeoEntry entry) => new(entry.Location.Lon, entry.Location.Lat, Member(entry.VehicleId));

    private static HashEntry[] ToHashEntries(VehicleGeoEntry entry) =>
        entry.BatteryPct is { } battery
            ? [new(CodeField, entry.Code), new(BatteryField, battery)]
            : [new(CodeField, entry.Code)];

    private static RedisValue Member(VehicleId vehicleId) => vehicleId.Value.ToString("D", CultureInfo.InvariantCulture);

    private static string TypeMember(VehicleTypeId typeId) => typeId.Value.ToString("D", CultureInfo.InvariantCulture);

    private static VehicleId ParseMember(RedisValue member) => new(Guid.Parse(member.ToString()));
}
