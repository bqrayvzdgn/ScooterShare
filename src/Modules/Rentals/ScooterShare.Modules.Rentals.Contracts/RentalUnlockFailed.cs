using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Rentals.Contracts;

/// <summary>
/// The vehicle did not unlock (no ack before the deadline, or the device rejected the command). Fleet frees the
/// vehicle, Billing releases the pre-authorization, Notifications tells the rider (ARCHITECTURE.md §9.2).
/// </summary>
public sealed record RentalUnlockFailed : IntegrationEvent
{
    public required Guid RentalId { get; init; }

    public required Guid VehicleId { get; init; }

    /// <summary>One of <see cref="RentalUnlockFailureReasons"/>.</summary>
    public required string Reason { get; init; }
}

/// <summary>Values of <see cref="RentalUnlockFailed.Reason"/>.</summary>
public static class RentalUnlockFailureReasons
{
    public const string Timeout = "timeout";
    public const string Rejected = "rejected";
}
