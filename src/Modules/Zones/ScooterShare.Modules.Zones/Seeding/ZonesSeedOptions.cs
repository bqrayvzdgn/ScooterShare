namespace ScooterShare.Modules.Zones.Seeding;

/// <summary>Development seed; bound from <c>Zones:Seed</c>.</summary>
internal sealed class ZonesSeedOptions
{
    public const string SectionName = "Zones:Seed";

    /// <summary>Off by default; only appsettings.Development.json turns it on (like the Fleet seed, K16).</summary>
    public bool Enabled { get; set; }
}
