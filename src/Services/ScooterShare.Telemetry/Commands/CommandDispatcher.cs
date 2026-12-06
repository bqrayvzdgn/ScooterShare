using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScooterShare.Telemetry.Infrastructure;

namespace ScooterShare.Telemetry.Commands;

/// <summary>
/// Publishes new commands, resends unanswered ones and expires those past their deadline (ARCHITECTURE.md §9.2).
/// </summary>
/// <remarks>
/// <para>
/// Database-driven: the work list is the <c>device_commands</c> table, not memory, so a restart (or a crash between
/// two resends) loses nothing. Every <see cref="CommandOptions.PollInterval"/> one transaction locks the due rows with
/// <c>FOR UPDATE SKIP LOCKED</c>: with several Telemetry replicas each row is handled by exactly one of them, and no
/// replica waits for another's locks.
/// </para>
/// <para>
/// The publish happens before the commit. If the commit then fails, the command is published again on the next pass;
/// that is safe because the device runs a command ID only once.
/// </para>
/// </remarks>
internal sealed partial class CommandDispatcher(
    IServiceScopeFactory scopeFactory,
    CommandGateway gateway,
    IOptions<CommandOptions> options,
    TimeProvider timeProvider,
    ILogger<CommandDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(options.Value.PollInterval, timeProvider);
            do
            {
                try
                {
                    await DispatchDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    // Database down: the rows are untouched (rolled back) and the next pass tries again.
                    LogPassFailed(logger, ex);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    /// <summary>One pass over the due commands. Returns how many were handled.</summary>
    public async Task<int> DispatchDueAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TelemetryDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        var batchSize = settings.BatchSize;
        var due = await db.DeviceCommands
            .FromSql($"""
                SELECT *, xmin FROM telemetry.device_commands
                WHERE status IN ('pending', 'sent') AND next_attempt_at <= {now}
                ORDER BY next_attempt_at
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        foreach (var command in due)
        {
            if (command.Expire(now))
            {
                TelemetryService.CommandsExpired.Add(1);
                LogExpired(logger, command.CommandId, command.VehicleId, command.Attempts);
                continue;
            }

            bool published;
            try
            {
                published = await gateway.PublishAsync(command, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Broker unreachable: keep the rest for the next pass (expiry still happens on time).
                LogPublishFailed(logger, ex, command.CommandId);
                break;
            }

            if (published)
            {
                command.MarkSent(now, settings.ResendPolicy);
                TelemetryService.CommandsSent.Add(1, new KeyValuePair<string, object?>("resend", command.Attempts > 1));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return due.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Command {CommandId} for vehicle {VehicleId} expired after {Attempts} attempts")]
    private static partial void LogExpired(ILogger logger, Guid commandId, Guid vehicleId, int attempts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not publish command {CommandId}; retrying on the next pass")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid commandId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Command dispatch pass failed; retrying on the next pass")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);
}
