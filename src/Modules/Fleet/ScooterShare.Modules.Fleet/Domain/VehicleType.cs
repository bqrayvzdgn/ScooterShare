using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Fleet.Contracts;

namespace ScooterShare.Modules.Fleet.Domain;

/// <summary>GBFS <c>form_factor</c>; only standing scooters are in scope.</summary>
internal enum VehicleFormFactor
{
    ScooterStanding,
}

/// <summary>GBFS <c>propulsion_type</c>; only electric is in scope.</summary>
internal enum VehiclePropulsion
{
    Electric,
}

/// <summary>
/// A kind of vehicle, modelled on the GBFS <c>vehicle_types.json</c> entry. Zone rules and pricing plans apply
/// per type, so the type is what lets "scooters may not ride in the park" be expressed.
/// </summary>
internal sealed class VehicleType : AggregateRoot<VehicleTypeId>
{
    /// <summary>Also the width of the database column.</summary>
    public const int MaxCodeLength = 32;

    private VehicleType(VehicleTypeId id, string code, VehicleFormFactor formFactor, VehiclePropulsion propulsion, int maxRangeM)
        : base(id)
    {
        Code = code;
        FormFactor = formFactor;
        Propulsion = propulsion;
        MaxRangeM = maxRangeM;
    }

    public string Code { get; private set; }

    public VehicleFormFactor FormFactor { get; private set; }

    public VehiclePropulsion Propulsion { get; private set; }

    /// <summary>Distance a fully charged vehicle can travel (GBFS <c>max_range_meters</c>).</summary>
    public int MaxRangeM { get; private set; }

    public static string NormalizeCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToLowerInvariant();
    }

    public static Result<VehicleType> Create(string code, VehicleFormFactor formFactor, VehiclePropulsion propulsion, int maxRangeM)
    {
        var normalizedCode = NormalizeCode(code ?? string.Empty);
        if (!IsValidCode(normalizedCode))
        {
            return FleetErrors.InvalidVehicleTypeCode;
        }

        if (maxRangeM <= 0)
        {
            return FleetErrors.InvalidMaxRange;
        }

        return new VehicleType(VehicleTypeId.New(), normalizedCode, formFactor, propulsion, maxRangeM);
    }

    private static bool IsValidCode(string code) =>
        code.Length is > 0 and <= MaxCodeLength
        && code.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '-');
}
