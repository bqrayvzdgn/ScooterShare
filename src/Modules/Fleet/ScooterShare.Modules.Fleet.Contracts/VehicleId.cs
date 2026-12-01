using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Fleet.Contracts;

/// <summary>Identifies a vehicle across modules (Rentals, Telemetry and Zones all refer to it).</summary>
public readonly record struct VehicleId(Guid Value) : IStronglyTypedId<VehicleId>
{
    public static VehicleId From(Guid value) => new(value);

    public static VehicleId New() => new(Guid.CreateVersion7());
}
