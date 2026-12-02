using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Fleet.Contracts;

namespace ScooterShare.Modules.Fleet.Domain;

internal sealed record VehicleRegisteredDomainEvent(VehicleId VehicleId, VehicleTypeId VehicleTypeId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// A scooter in the fleet. <see cref="Code"/> is the human-readable label printed on the vehicle (<c>KDK-0001</c>);
/// <see cref="Entity{TId}.Id"/> is what other modules store.
/// </summary>
internal sealed class Vehicle : AggregateRoot<VehicleId>
{
    /// <summary>Also the width of the database column.</summary>
    public const int MaxCodeLength = 16;

    private Vehicle(VehicleId id, string code, VehicleTypeId vehicleTypeId, VehicleState state, DateTimeOffset registeredAt)
        : base(id)
    {
        Code = code;
        VehicleTypeId = vehicleTypeId;
        State = state;
        RegisteredAt = registeredAt;
    }

    public string Code { get; private set; }

    public VehicleTypeId VehicleTypeId { get; private set; }

    public VehicleState State { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>Codes are compared case-insensitively, so they are stored in one canonical form.</summary>
    public static string NormalizeCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToUpperInvariant();
    }

    /// <summary>A new vehicle starts in MDS <c>unknown</c>: nothing is known until the device reports in.</summary>
    public static Result<Vehicle> Register(string code, VehicleTypeId vehicleTypeId, DateTimeOffset now)
    {
        var normalizedCode = NormalizeCode(code ?? string.Empty);
        if (!IsValidCode(normalizedCode))
        {
            return FleetErrors.InvalidVehicleCode;
        }

        if (vehicleTypeId.Value == Guid.Empty)
        {
            return FleetErrors.InvalidVehicleType;
        }

        var vehicle = new Vehicle(VehicleId.New(), normalizedCode, vehicleTypeId, VehicleState.Unknown, now);
        vehicle.Raise(new VehicleRegisteredDomainEvent(vehicle.Id, vehicleTypeId, now));
        return vehicle;
    }

    private static bool IsValidCode(string code) =>
        code.Length is > 0 and <= MaxCodeLength
        && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-');
}
