using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace ScooterShare.Modules.Fleet.Infrastructure.Geo;

/// <summary>
/// Rebuilds the Redis map from PostgreSQL once while the host starts (registered after migrations and seed).
/// This is what makes Redis safe to lose: a restart, an empty Redis or missed events are all repaired here.
/// </summary>
/// <remarks>
/// A state change that is consumed while the rebuild runs can be overwritten by the slightly older snapshot; the
/// next change of that vehicle, or the next restart, corrects it. Accepted because Redis is only a read copy
/// (ARCHITECTURE.md §12).
/// </remarks>
internal sealed partial class GeoIndexRebuildService(IServiceScopeFactory scopeFactory, ILogger<GeoIndexRebuildService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var count = await scope.ServiceProvider.GetRequiredService<VehicleGeoProjection>().RebuildAsync(cancellationToken);
            LogRebuilt(logger, count);
        }
        catch (Exception ex) when (ex is RedisException or RedisTimeoutException)
        {
            // Without Redis the nearby search falls back to PostGIS; the app must still start.
            LogRedisUnavailable(logger, ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Fleet geo index rebuilt with {Count} available vehicles")]
    private static partial void LogRebuilt(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fleet geo index was not rebuilt: Redis is unavailable")]
    private static partial void LogRedisUnavailable(ILogger logger, Exception exception);
}
