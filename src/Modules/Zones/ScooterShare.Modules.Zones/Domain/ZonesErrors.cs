using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.Modules.Zones.Domain;

/// <summary>Every business error the module can return; the code ends up in the response's <c>type</c> field.</summary>
internal static class ZonesErrors
{
    public static readonly Error InvalidName = Error.Validation(
        "zones.invalid_name", $"A zone needs a name of 1-{Zone.MaxNameLength} characters and a language tag.");

    public static readonly Error InvalidPriority = Error.Validation(
        "zones.invalid_priority", "A zone's priority must not be negative.");

    public static readonly Error InvalidValidity = Error.Validation(
        "zones.invalid_validity", "A zone's start must be before its end.");

    public static readonly Error InvalidSpeed = Error.Validation(
        "zones.invalid_speed", "maximum_speed_kph must not be negative.");

    /// <summary>The feed could not be read; the message says where (feature index, field).</summary>
    public static Error InvalidFeed(string detail) => Error.Validation("zones.invalid_feed", detail);

    public static Error InvalidGeometry(string detail) => Error.Validation("zones.invalid_geometry", detail);
}
