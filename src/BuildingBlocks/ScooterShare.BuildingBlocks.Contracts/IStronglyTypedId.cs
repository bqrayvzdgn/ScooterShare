namespace ScooterShare.BuildingBlocks.Contracts;

/// <summary>
/// Marker for strongly-typed aggregate IDs such as <c>readonly record struct VehicleId(Guid Value)</c>.
/// Lets EF Core conventions map every ID to a <c>uuid</c> column without per-property configuration,
/// and stops the compiler from mixing a <c>VehicleId</c> with a <c>UserId</c>.
/// </summary>
public interface IStronglyTypedId<TSelf>
    where TSelf : struct, IStronglyTypedId<TSelf>
{
    Guid Value { get; }

    static abstract TSelf From(Guid value);
}
