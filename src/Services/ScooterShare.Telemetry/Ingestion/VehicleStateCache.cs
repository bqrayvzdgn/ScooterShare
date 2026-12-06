using System.Globalization;
using StackExchange.Redis;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>
/// The latest known state of each scooter in Redis (<c>telemetry:vehicle:{id}:state</c>, §12), for fast reads.
/// </summary>
/// <remarks>
/// Derived data: PostgreSQL is the source of truth, so a Redis failure is logged and the pipeline carries on. Only the
/// newest report by <c>(epoch, seq)</c> is written; until step 2.4 adds an atomic compare-and-set script, the check
/// happens in the database (<c>devices.last_epoch/last_seq</c>) just before this write.
/// </remarks>
internal sealed partial class VehicleStateCache(IConnectionMultiplexer redis, ILogger<VehicleStateCache> logger)
{
    public static RedisKey KeyFor(Guid vehicleId) => $"telemetry:vehicle:{vehicleId:D}:state";

    public async Task WriteAsync(IReadOnlyCollection<IngestedTelemetry> latest)
    {
        if (latest.Count == 0)
        {
            return;
        }

        try
        {
            var database = redis.GetDatabase();
            await Task.WhenAll(latest.Select(t => database.HashSetAsync(KeyFor(t.VehicleId), Fields(t))));
        }
        catch (RedisException ex)
        {
            LogRedisFailed(logger, ex, latest.Count);
        }
    }

    private static HashEntry[] Fields(IngestedTelemetry t)
    {
        var p = t.Payload;
        return
        [
            new("lat", p.Lat),
            new("lon", p.Lon),
            new("accM", p.AccM),
            new("speedKph", p.SpeedKph),
            new("batteryPct", p.BatteryPct),
            new("locked", p.Locked),
            new("epoch", p.Epoch),
            new("seq", p.Seq),
            new("ts", p.Ts.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)),
        ];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not update the Redis state of {Count} vehicles; PostgreSQL has the data")]
    private static partial void LogRedisFailed(ILogger logger, Exception exception, int count);
}
