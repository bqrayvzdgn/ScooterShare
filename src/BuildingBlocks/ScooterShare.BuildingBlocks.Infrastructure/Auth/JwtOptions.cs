using System.ComponentModel.DataAnnotations;

namespace ScooterShare.BuildingBlocks.Infrastructure.Auth;

/// <summary>
/// JWT settings shared by whoever issues tokens (Identity) and whoever validates them (every host).
/// Bound from <c>Auth:Jwt</c> and validated at startup, so a missing signing key fails fast.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Auth:Jwt";

    /// <summary>HS256 needs a key of at least 256 bits; 32 ASCII characters is the smallest safe value.</summary>
    public const int MinSigningKeyLength = 32;

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    /// <summary>Secret shared between issuer and validator. Never committed; comes from user-secrets or the environment.</summary>
    [Required]
    [MinLength(MinSigningKeyLength)]
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Access tokens are short-lived on purpose: they cannot be revoked, only outwaited.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "24:00:00")]
    public TimeSpan AccessTokenLifetime { get; set; }

    /// <summary>Tolerated difference between the issuer's and the validator's clocks.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:05:00")]
    public TimeSpan ClockSkew { get; set; }
}
