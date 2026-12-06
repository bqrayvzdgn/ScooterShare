using System.Collections.Concurrent;
using MassTransit;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Telemetry.Contracts.Vehicles;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>
/// A second, separate MassTransit bus that plays the monolith: it publishes Fleet's real event types into the same
/// RabbitMQ, the way Fleet's Outbox does from the API process, and records the events Telemetry publishes back.
/// </summary>
/// <remarks>
/// It has to be a separate bus. In production Fleet's type and Telemetry's <c>[EntityName]</c> copy never live in the
/// same process; publishing Fleet's type through the Telemetry host's own bus would put both CLR types on one exchange
/// name inside one bus, which MassTransit does not support (the publish never completes).
/// </remarks>
public sealed class FleetSideBus : IAsyncDisposable
{
    private readonly IBusControl _bus;

    private FleetSideBus(IBusControl bus, ConcurrentQueue<VehiclePositionChanged> positions)
    {
        _bus = bus;
        Positions = positions;
    }

    /// <summary>Every <c>VehiclePositionChanged</c> Telemetry has published since the bus started.</summary>
    public ConcurrentQueue<VehiclePositionChanged> Positions { get; }

    public static async Task<FleetSideBus> StartAsync(string rabbitMqConnectionString, CancellationToken cancellationToken)
    {
        var positions = new ConcurrentQueue<VehiclePositionChanged>();
        var bus = Bus.Factory.CreateUsingRabbitMq(rabbit =>
        {
            rabbit.Host(new Uri(rabbitMqConnectionString));

            // Listens the way Fleet's VehiclePositionChangedConsumer does, on a test-only queue.
            rabbit.ReceiveEndpoint("telemetry-tests.vehicle-position-changed", endpoint =>
                endpoint.Handler<VehiclePositionChanged>(context =>
                {
                    positions.Enqueue(context.Message);
                    return Task.CompletedTask;
                }));

            // Same publish topology as the monolith (MessagingExtensions): only concrete events get an exchange.
            rabbit.Publish<IIntegrationEvent>(p => p.Exclude = true);
            rabbit.Publish<IntegrationEvent>(p => p.Exclude = true);
        });
        await bus.StartAsync(cancellationToken);
        return new FleetSideBus(bus, positions);
    }

    public Task PublishAsync<T>(T message, CancellationToken cancellationToken)
        where T : class => _bus.Publish(message, cancellationToken);

    public async ValueTask DisposeAsync() => await _bus.StopAsync();
}
