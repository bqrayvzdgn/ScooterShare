using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Identity.Domain;

internal readonly record struct RefreshTokenId(Guid Value) : IStronglyTypedId<RefreshTokenId>
{
    public static RefreshTokenId From(Guid value) => new(value);

    public static RefreshTokenId New() => new(Guid.CreateVersion7());
}
