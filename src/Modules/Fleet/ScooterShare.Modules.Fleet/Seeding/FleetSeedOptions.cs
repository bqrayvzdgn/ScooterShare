using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Modules.Fleet.Seeding;

/// <summary>Development seed; bound from <c>Fleet:Seed</c> and validated at startup.</summary>
internal sealed class FleetSeedOptions
{
    public const string SectionName = "Fleet:Seed";

    /// <summary>Off by default; only appsettings.Development.json turns it on (K16).</summary>
    public bool Enabled { get; set; }

    /// <summary>The upper bound keeps the four-digit code suffix (<c>KDK-0001</c>) valid.</summary>
    [Range(1, 9999)]
    public int VehicleCount { get; set; }

    /// <summary>Printed on the vehicle before the number, e.g. <c>KDK</c> for Kadıköy.</summary>
    [Required]
    [RegularExpression("^[A-Z]{1,8}$")]
    public string VehicleCodePrefix { get; set; } = string.Empty;

    /// <summary>GBFS <c>max_range_meters</c> of the seeded vehicle type.</summary>
    [Range(1, 1_000_000)]
    public int MaxRangeM { get; set; }

    /// <summary>
    /// Until the simulator reports positions (Faz 2), the seed puts each vehicle on the map itself: it calls
    /// <c>Vehicle.ReportLocation</c>, which makes the vehicle <c>available</c>. Integration tests turn it off to
    /// get vehicles that are still <c>unknown</c>.
    /// </summary>
    public bool PlaceVehicles { get; set; }

    /// <summary>Centre of the area the vehicles are spread over (WGS84).</summary>
    [Range(-90.0, 90.0)]
    public double CenterLat { get; set; }

    [Range(-180.0, 180.0)]
    public double CenterLon { get; set; }

    /// <summary>Radius of the area, in metres.</summary>
    [Range(1, 50_000)]
    public int SpreadM { get; set; }
}
