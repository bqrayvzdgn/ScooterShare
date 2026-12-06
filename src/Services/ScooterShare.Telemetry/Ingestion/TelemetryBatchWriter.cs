using Microsoft.Extensions.Options;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>
/// Takes whatever is waiting in the <see cref="IngestionQueue"/> (up to a batch), writes it in one transaction and
/// only then acknowledges the MQTT messages. A failed write is retried until it succeeds; a single bad message
/// cannot get here (the validator filtered it), so a failure means the database itself is unavailable.
/// </summary>
internal sealed partial class TelemetryBatchWriter(
    IngestionQueue queue,
    IServiceScopeFactory scopeFactory,
    IOptions<IngestionOptions> options,
    TimeProvider timeProvider,
    ILogger<TelemetryBatchWriter> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var batch = new List<PendingMessage>(settings.BatchSize);
        try
        {
            while (await queue.Reader.WaitToReadAsync(stoppingToken))
            {
                batch.Clear();
                while (batch.Count < settings.BatchSize && queue.Reader.TryRead(out var message))
                {
                    batch.Add(message);
                }

                var valid = batch.Where(m => m.Telemetry is not null).Select(m => m.Telemetry!).ToList();
                if (valid.Count > 0)
                {
                    await PersistUntilDoneAsync(valid, settings.RetryDelay, stoppingToken);
                }

                await AcknowledgeAsync(batch, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: the current batch is not acknowledged and the broker redelivers it.
        }
    }

    private async Task PersistUntilDoneAsync(List<IngestedTelemetry> batch, TimeSpan retryDelay, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TelemetryBatchPersister>().PersistAsync(batch, cancellationToken);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                TelemetryService.BatchFailures.Add(1);
                LogBatchFailed(logger, ex, batch.Count, retryDelay);
                await Task.Delay(retryDelay, timeProvider, cancellationToken);
            }
        }
    }

    private async Task AcknowledgeAsync(List<PendingMessage> batch, CancellationToken cancellationToken)
    {
        foreach (var message in batch)
        {
            try
            {
                await message.Delivery.AcknowledgeAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // The connection dropped after the commit: the broker will redeliver, and the primary key makes the
                // second copy a no-op.
                LogAckFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Writing a batch of {Count} telemetry messages failed; retrying in {Delay}")]
    private static partial void LogBatchFailed(ILogger logger, Exception exception, int count, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Could not acknowledge a stored message; the broker will redeliver it")]
    private static partial void LogAckFailed(ILogger logger, Exception exception);
}
