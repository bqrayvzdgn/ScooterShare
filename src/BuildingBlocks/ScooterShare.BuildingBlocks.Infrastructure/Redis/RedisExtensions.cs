using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace ScooterShare.BuildingBlocks.Infrastructure.Redis;

public static class RedisExtensions
{
    public const string ConnectionStringName = "Redis";

    /// <summary>
    /// Registers one shared <see cref="IConnectionMultiplexer"/> for the process. Several modules may call this; the
    /// first registration wins.
    /// </summary>
    /// <remarks>
    /// StackExchange.Redis in one paragraph: a single multiplexer keeps one connection to Redis and runs every
    /// command from every thread over it, so it is created once and shared, never per request.
    /// <c>AbortOnConnectFail = false</c> lets the application start while Redis is down and reconnect in the
    /// background. That matches ARCHITECTURE.md §12: everything in Redis is derived data, so losing Redis makes
    /// the system slower, not broken.
    /// </remarks>
    public static IServiceCollection AddScooterShareRedis(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is missing.");

        services.TryAddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = false;
            // While disconnected, fail a command at once instead of queueing it until a timeout: callers that
            // have a fallback (the PostGIS nearby search) should use it now, not after seconds of waiting.
            options.BacklogPolicy = BacklogPolicy.FailFast;
            return ConnectionMultiplexer.Connect(options);
        });
        return services;
    }
}
