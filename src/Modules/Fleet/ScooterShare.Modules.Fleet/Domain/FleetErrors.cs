using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.Modules.Fleet.Domain;

/// <summary>Every business error the module can return; the code ends up in the response's <c>type</c> field.</summary>
internal static class FleetErrors
{
    public static readonly Error InvalidVehicleCode = Error.Validation(
        "fleet.invalid_vehicle_code", $"The vehicle code must be 1-{Vehicle.MaxCodeLength} characters of A-Z, 0-9 and '-'.");

    public static readonly Error InvalidVehicleType = Error.Validation(
        "fleet.invalid_vehicle_type", "A vehicle must belong to a vehicle type.");

    public static readonly Error InvalidVehicleTypeCode = Error.Validation(
        "fleet.invalid_vehicle_type_code", $"The vehicle type code must be 1-{VehicleType.MaxCodeLength} characters of a-z, 0-9, '_' and '-'.");

    public static readonly Error InvalidStateTransition = Error.Conflict(
        "fleet.invalid_state_transition", "The event is not allowed in the vehicle's current MDS state.");

    public static readonly Error InvalidBatteryLevel = Error.Validation(
        "fleet.invalid_battery_level", "The battery level must be between 0 and 100 percent.");

    public static readonly Error InvalidCoordinates = Error.Validation(
        "fleet.invalid_coordinates", "Latitude must be between -90 and 90 and longitude between -180 and 180.");

    public static readonly Error InvalidSearchRadius = Error.Validation(
        "fleet.invalid_search_radius", "The search radius must be a positive number of metres, no larger than the configured maximum.");

    public static readonly Error InvalidMaxRange = Error.Validation(
        "fleet.invalid_max_range", "The maximum range must be a positive number of metres.");
}
