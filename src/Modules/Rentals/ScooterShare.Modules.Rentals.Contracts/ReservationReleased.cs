using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Rentals.Contracts;

/// <summary>
/// A reservation ended without a ride (it expired or the rider cancelled it). Fleet frees the vehicle and Billing
/// releases the pre-authorization.
/// </summary>
public sealed record ReservationReleased : IntegrationEvent
{
    public required Guid RentalId { get; init; }

    public required Guid VehicleId { get; init; }

    /// <summary>Why it ended, e.g. <c>expired</c> or <c>cancelled</c>.</summary>
    public required string Reason { get; init; }
}
