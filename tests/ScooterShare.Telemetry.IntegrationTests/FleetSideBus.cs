using MassTransit;
using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// A second, separate MassTransit bus that plays the monolith: it publishes Fleet's real event types into the same
/// RabbitMQ, the way Fleet's Outbox does from the API process.
/// </summary>
/// <remarks>
/// It has to be a separate bus. In production Fleet's type and Telemetry's <c>[EntityName]</c> copy never live in the
/// same process; publishing Fleet's type through the Telemetry host's own bus would put both CLR types on one exchange
/// name inside one bus, which MassTransit does not support (the publish never completes).
/// </remarks>
public sealed class FleetSideBus : IAsyncDisposable
{
    private readonly IBusControl _bus;

    private FleetSideBus(IBusControl bus) => _bus = bus;

    public static async Task<FleetSideBus> StartAsync(string rabbitMqConnectionString, CancellationToken cancellationToken)
    {
        var bus = Bus.Factory.CreateUsingRabbitMq(rabbit =>
        {
            rabbit.Host(new Uri(rabbitMqConnectionString));

            // Same publish topology as the monolith (MessagingExtensions): only concrete events get an exchange.
            rabbit.Publish<IIntegrationEvent>(p => p.Exclude = true);
            rabbit.Publish<IntegrationEvent>(p => p.Exclude = true);
        });
        await bus.StartAsync(cancellationToken);
        return new FleetSideBus(bus);
    }

    public Task PublishAsync<T>(T message, CancellationToken cancellationToken)
        where T : class => _bus.Publish(message, cancellationToken);

    public async ValueTask DisposeAsync() => await _bus.StopAsync();
}
