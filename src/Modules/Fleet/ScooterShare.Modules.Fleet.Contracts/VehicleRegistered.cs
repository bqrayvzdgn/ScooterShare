using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Fleet.Contracts;

/// <summary>
/// A vehicle joined the fleet. Telemetry creates the device credentials from it and Rentals adds it to its
/// read model. The schema only ever grows: fields may be added, never removed or renamed (that needs a V2).
/// </summary>
public sealed record VehicleRegistered : IntegrationEvent
{
    public required Guid VehicleId { get; init; }

    public required Guid VehicleTypeId { get; init; }
}
