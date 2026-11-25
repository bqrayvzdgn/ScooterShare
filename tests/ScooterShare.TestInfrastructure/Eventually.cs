using System.Diagnostics;

namespace ScooterShare.TestInfrastructure;

/// <summary>
/// Polling helper for asynchronous outcomes (a message being consumed, a row appearing). Tests never
/// sleep for a fixed time; they poll a condition until it holds or the timeout expires.
/// </summary>
public static class Eventually
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    public static async Task<T> UntilAsync<T>(
        Func<CancellationToken, Task<T>> probe,
        Func<T, bool> condition,
        CancellationToken cancellationToken,
        TimeSpan? timeout = null,
        string? because = null)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(condition);

        var limit = timeout ?? DefaultTimeout;
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            var value = await probe(cancellationToken);
            if (condition(value))
            {
                return value;
            }

            if (stopwatch.Elapsed > limit)
            {
                throw new TimeoutException($"Condition not met within {limit}{(because is null ? string.Empty : $": {because}")}. Last value: {value}");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }
}
