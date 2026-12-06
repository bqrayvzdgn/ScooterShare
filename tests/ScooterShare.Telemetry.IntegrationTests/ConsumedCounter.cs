using MassTransit;
using ScooterShare.Telemetry.IntegrationEventHandlers.Contracts;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// Counts finished consume attempts of <c>VehicleRegistered</c> (including ones the Inbox skipped), so a test knows
/// when a redelivered copy has been handled instead of guessing with a delay.
/// </summary>
internal sealed class ConsumedCounter : IConsumeObserver
{
    private int _vehicleRegistered;

    public int VehicleRegistered => Volatile.Read(ref _vehicleRegistered);

    public Task PreConsume<T>(ConsumeContext<T> context)
        where T : class => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context)
        where T : class
    {
        if (context.Message is VehicleRegistered)
        {
            Interlocked.Increment(ref _vehicleRegistered);
        }

        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception)
        where T : class => Task.CompletedTask;
}
