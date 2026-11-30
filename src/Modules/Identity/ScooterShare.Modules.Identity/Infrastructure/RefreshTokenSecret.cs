using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace ScooterShare.Modules.Identity.Infrastructure;

/// <summary>Creates refresh token secrets and the hashes that are stored instead of them.</summary>
internal static class RefreshTokenSecret
{
    /// <summary>256 bits of randomness: impossible to guess, so a plain fast hash is enough (unlike passwords).</summary>
    private const int SecretByteCount = 32;

    /// <summary>A SHA-256 hash written as hexadecimal text is always this long.</summary>
    public const int HashLength = 64;

    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SecretByteCount));

    public static string Hash(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    }
}
