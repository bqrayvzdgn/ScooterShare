using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Identity.Contracts;

/// <summary>
/// A new account was created. Billing creates the customer record from it and Notifications sends the
/// welcome e-mail. The schema only ever grows: new fields may be added, existing ones are never removed
/// or renamed (that would need a <c>UserRegisteredV2</c>).
/// </summary>
public sealed record UserRegistered : IntegrationEvent
{
    public required Guid UserId { get; init; }

    public required string Email { get; init; }

    public required string DisplayName { get; init; }
}
