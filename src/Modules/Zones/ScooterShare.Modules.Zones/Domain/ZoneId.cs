using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Zones.Domain;

internal readonly record struct ZoneId(Guid Value) : IStronglyTypedId<ZoneId>
{
    public static ZoneId From(Guid value) => new(value);

    public static ZoneId New() => new(Guid.CreateVersion7());
}
