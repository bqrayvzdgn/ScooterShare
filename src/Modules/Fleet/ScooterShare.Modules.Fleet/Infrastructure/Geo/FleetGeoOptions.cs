using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Modules.Fleet.Infrastructure.Geo;

/// <summary>Limits of <c>GET /vehicles/nearby</c>; bound from <c>Fleet:Geo</c> and validated at startup.</summary>
internal sealed class FleetGeoOptions
{
    public const string SectionName = "Fleet:Geo";

    /// <summary>Used when the caller sends no radius; ARCHITECTURE.md §12 uses 500 m.</summary>
    [Range(1, 50_000)]
    public int DefaultRadiusM { get; set; }

    /// <summary>A larger radius is refused with 400, so one request cannot list the whole city.</summary>
    [Range(1, 50_000)]
    public int MaxRadiusM { get; set; }

    /// <summary>The answer holds at most this many vehicles, the closest ones.</summary>
    [Range(1, 1_000)]
    public int MaxResults { get; set; }
}
