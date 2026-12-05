using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Infrastructure.Geo;

namespace ScooterShare.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>fleet.vehicle-state-changed</c>. Fleet consumes its own event to keep the Redis map in step: a vehicle
/// that becomes <c>available</c> appears on it, any other state takes it off.
/// </summary>
/// <remarks>
/// Why an event and not a Redis write right after <c>SaveChanges</c>? The Outbox guarantees the event is published
/// once the state change has committed, even if the process dies a moment later; a direct write could be lost or
/// could run for a change that then rolled back. If this message arrives twice, the Inbox skips the second copy,
/// and even without it the projection reads the current row, so the result would be the same.
/// </remarks>
internal sealed class VehicleStateChangedConsumer(
    FleetDbContext dbContext,
    VehicleGeoProjection projection,
    TimeProvider timeProvider,
    ILogger<VehicleStateChangedConsumer> logger)
    : IdempotentConsumer<VehicleStateChanged, FleetDbContext>(dbContext, timeProvider, logger)
{
    protected override Task HandleAsync(VehicleStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // A Redis failure throws, the Inbox row rolls back and MassTransit retries the message.
        return projection.ProjectAsync(new VehicleId(message.VehicleId), cancellationToken);
    }
}
