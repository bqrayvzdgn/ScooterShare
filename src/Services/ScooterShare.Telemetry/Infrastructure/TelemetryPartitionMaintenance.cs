using Microsoft.EntityFrameworkCore;

namespace ScooterShare.Telemetry.Infrastructure;

/// <summary>
/// Creates the daily partitions of <c>telemetry_points</c> ahead of time: yesterday through <see cref="DaysAhead"/>
/// days from now, at startup and then every hour.
/// </summary>
/// <remarks>
/// <para>
/// <b>Partitioning</b> splits one big table into one physical table per day. A query for "today" reads only today's
/// partition, and deleting old data is <c>DROP TABLE</c> on a partition instead of a slow <c>DELETE</c>.
/// </para>
/// <para>
/// The startup run finishes before the ingestion services start (hosted services start in registration order), so
/// the first rows already land in their own day. A row whose day has no partition goes to the <c>DEFAULT</c>
/// partition instead of failing; PostgreSQL then refuses to create that day's partition later, which is logged.
/// </para>
/// </remarks>
internal sealed partial class TelemetryPartitionMaintenance(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<TelemetryPartitionMaintenance> logger) : IHostedService, IDisposable
{
    public const int DaysAhead = 7;

    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    private readonly CancellationTokenSource _stopping = new();
    private Task? _loop;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await EnsurePartitionsAsync(cancellationToken);
        _loop = RunAsync(_stopping.Token);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        if (_loop is not null)
        {
            await _loop.WaitAsync(cancellationToken);
        }
    }

    public void Dispose() => _stopping.Dispose();

    /// <summary>Creates any missing partition from yesterday to <see cref="DaysAhead"/> days ahead (UTC days).</summary>
    public async Task EnsurePartitionsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TelemetryDbContext>();
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        for (var day = today.AddDays(-1); day <= today.AddDays(DaysAhead); day = day.AddDays(1))
        {
            try
            {
                // DDL cannot take parameters; the SQL function builds the statement safely with format('%I', ...).
                await db.Database.ExecuteSqlAsync($"SELECT telemetry.ensure_daily_partition({day})", cancellationToken);
            }
            catch (Npgsql.PostgresException ex)
            {
                LogPartitionFailed(logger, ex, day);
            }
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Period, timeProvider);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                try
                {
                    await EnsurePartitionsAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogMaintenanceFailed(logger, ex);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not create the telemetry partition for {Day}")]
    private static partial void LogPartitionFailed(ILogger logger, Exception exception, DateOnly day);

    [LoggerMessage(Level = LogLevel.Error, Message = "Telemetry partition maintenance failed; retrying in an hour")]
    private static partial void LogMaintenanceFailed(ILogger logger, Exception exception);
}
