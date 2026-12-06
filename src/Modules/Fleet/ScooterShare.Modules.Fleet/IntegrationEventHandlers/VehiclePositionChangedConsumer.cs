using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Infrastructure;
using ScooterShare.Modules.Fleet.Infrastructure.Geo;
using ScooterShare.Telemetry.Contracts.Vehicles;

namespace ScooterShare.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>fleet.vehicle-position-changed</c>. Moves the vehicle to its reported position and keeps the Redis
/// "nearby" map in step (§12, K20).
/// </summary>
/// <remarks>
/// If this message arrives twice, the Inbox skips the second copy. If an older position arrives after a newer one,
/// <c>Vehicle.ReportLocation</c> ignores it, and the projection reads the row rather than the event, so Redis always
/// ends up matching the database.
/// </remarks>
internal sealed partial class VehiclePositionChangedConsumer(
    FleetDbContext dbContext,
    VehicleGeoProjection projection,
    TimeProvider timeProvider,
    ILogger<VehiclePositionChangedConsumer> logger)
    : IdempotentConsumer<VehiclePositionChanged, FleetDbContext>(dbContext, timeProvider, logger)
{
    private const string Source = "telemetry";

    protected override async Task HandleAsync(VehiclePositionChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var vehicleId = new VehicleId(message.VehicleId);
        var vehicle = await DbContext.Vehicles.SingleOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);
        if (vehicle is null)
        {
            LogUnknownVehicle(logger, message.VehicleId);
            return;
        }

        var result = vehicle.ReportLocation(message.Location, message.BatteryPct, message.DeviceTs, Source);
        if (result.IsFailure)
        {
            LogRejected(logger, message.VehicleId, result.Error.Code);
            return;
        }

        // Save inside the open transaction so the projection reads the new row; a Redis failure throws, everything
        // rolls back and MassTransit retries.
        await DbContext.SaveChangesAsync(cancellationToken);
        await projection.ProjectAsync(vehicleId, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Position for unknown vehicle {VehicleId} ignored")]
    private static partial void LogUnknownVehicle(ILogger logger, Guid vehicleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Position for vehicle {VehicleId} rejected: {ErrorCode}")]
    private static partial void LogRejected(ILogger logger, Guid vehicleId, string errorCode);
}
