using System.Diagnostics.CodeAnalysis;
using MassTransit;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging;

/// <summary>
/// Queue names are <c>&lt;module&gt;.&lt;event&gt;</c> (e.g. <c>fleet.trip-started</c>), so every module gets its
/// own queue per event and RabbitMQ fans each event out to all interested modules (ARCHITECTURE.md §13).
/// </summary>
public sealed class ModuleEndpointNameFormatter : KebabCaseEndpointNameFormatter
{
    public ModuleEndpointNameFormatter()
        : base(includeNamespace: false)
    {
    }

    public override string Consumer<T>() => $"{ModuleName(typeof(T))}.{base.Consumer<T>()}";

    /// <summary>
    /// <c>ScooterShare.Modules.Fleet.IntegrationEventHandlers.X</c> → <c>fleet</c>;
    /// <c>ScooterShare.Telemetry.X</c> → <c>telemetry</c>.
    /// </summary>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "Queue names are lower-case by convention; this is not a comparison.")]
    public static string ModuleName(Type consumerType)
    {
        ArgumentNullException.ThrowIfNull(consumerType);
        var segments = (consumerType.Namespace ?? string.Empty).Split('.');
        var index = Array.IndexOf(segments, "Modules");
        var name = index >= 0 && index + 1 < segments.Length ? segments[index + 1]
            : segments.Length > 1 ? segments[1]
            : segments[0];

        return name.ToLowerInvariant();
    }
}
