using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Modules.Billing.Seeding;

/// <summary>The default pricing plan; bound from <c>Billing:Seed</c> and validated at startup.</summary>
internal sealed class BillingSeedOptions
{
    public const string SectionName = "Billing:Seed";

    /// <summary>Off by default; only appsettings.Development.json turns it on (like the other seeds, K16).</summary>
    public bool Enabled { get; set; }

    [Required]
    [RegularExpression("^[A-Z]{3}$")]
    public string Currency { get; set; } = string.Empty;

    /// <summary>In minor units: 1000 = 10,00 TRY.</summary>
    [Range(0, 1_000_000)]
    public long UnlockFeeMinor { get; set; }

    [Range(0, 1_000_000)]
    public long PerMinuteMinor { get; set; }

    [Range(1, 1_000_000)]
    public long PreAuthorizationMinor { get; set; }
}
