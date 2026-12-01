using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Fleet.Contracts;

/// <summary>
/// Identifies a vehicle type. Zone rules (GBFS <c>vehicle_type_ids</c>) and pricing plans are keyed by it.
/// </summary>
public readonly record struct VehicleTypeId(Guid Value) : IStronglyTypedId<VehicleTypeId>
{
    public static VehicleTypeId From(Guid value) => new(value);

    public static VehicleTypeId New() => new(Guid.CreateVersion7());
}
