using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.BuildingBlocks.Infrastructure.Persistence;

/// <summary>Stores a strongly-typed ID (e.g. <c>VehicleId</c>) as a plain <c>uuid</c> column.</summary>
public sealed class StronglyTypedIdConverter<TId> : ValueConverter<TId, Guid>
    where TId : struct, IStronglyTypedId<TId>
{
    public StronglyTypedIdConverter()
        : base(id => id.Value, value => Create(value))
    {
    }

    // Expression trees cannot call static abstract interface members directly, hence the indirection.
    private static TId Create(Guid value) => TId.From(value);
}
