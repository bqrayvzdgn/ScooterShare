using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Background loop (one per module) that drains the module's Outbox. When a batch comes back full it
/// immediately takes the next one; otherwise it sleeps for <see cref="OutboxOptions.PollingInterval"/>.
/// </summary>
public sealed partial class OutboxProcessor<TContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<OutboxOptions> options,
    ILogger<OutboxProcessor<TContext>> logger) : BackgroundService
    where TContext : ModuleDbContext
{
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A transient failure (database or broker down) must not stop the loop; it is logged and retried.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var taken = 0;
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var publisher = scope.ServiceProvider.GetRequiredService<OutboxPublisher<TContext>>();
                taken = await publisher.PublishPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogBatchFailed(logger, ex, typeof(TContext).Name);
            }

            if (taken < options.Value.BatchSize)
            {
                try
                {
                    await Task.Delay(options.Value.PollingInterval, timeProvider, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox batch for {DbContext} failed; retrying after the polling interval")]
    private static partial void LogBatchFailed(ILogger logger, Exception exception, string dbContext);
}
