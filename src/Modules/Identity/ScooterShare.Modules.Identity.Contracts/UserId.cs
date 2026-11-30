using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Identity.Contracts;

/// <summary>
/// Identifies a user across modules (Billing keys its customer record by it). A dedicated type instead of a
/// bare <see cref="Guid"/> stops the compiler from mixing it up with a vehicle or rental id.
/// </summary>
public readonly record struct UserId(Guid Value) : IStronglyTypedId<UserId>
{
    public static UserId From(Guid value) => new(value);

    public static UserId New() => new(Guid.CreateVersion7());
}
