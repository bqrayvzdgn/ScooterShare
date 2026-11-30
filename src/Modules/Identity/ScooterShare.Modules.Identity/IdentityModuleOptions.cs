using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Modules.Identity;

/// <summary>Identity thresholds; bound from <c>Identity</c> in appsettings and validated at startup.</summary>
internal sealed class IdentityModuleOptions
{
    public const string SectionName = "Identity";

    [Range(1, 128)]
    public int MinPasswordLength { get; set; }

    /// <summary>Upper bound so nobody can make the server hash a multi-megabyte "password".</summary>
    [Range(8, 1024)]
    public int MaxPasswordLength { get; set; }

    [Range(typeof(TimeSpan), "01:00:00", "90.00:00:00")]
    public TimeSpan RefreshTokenLifetime { get; set; }
}
