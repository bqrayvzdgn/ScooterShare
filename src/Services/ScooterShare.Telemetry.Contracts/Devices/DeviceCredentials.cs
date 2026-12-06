using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ScooterShare.Telemetry.Contracts.Devices;

/// <summary>
/// MQTT credentials of a scooter. The username is the vehicle ID; the password is derived from it with a shared
/// provisioning secret, so the broker, the Telemetry service and the simulator all compute the same value
/// without ever storing or sending it (ARCHITECTURE.md K21).
/// </summary>
/// <remarks>
/// A real fleet would flash a random per-device credential (or a client certificate) at the factory. Deriving it
/// with HMAC is the development stand-in: whoever knows the secret can compute any device's password, so the
/// secret must be as protected as a master key, and leaking one password reveals nothing about the others.
/// </remarks>
public static class DeviceCredentials
{
    /// <summary>HMAC-SHA256 keys shorter than this are easy to guess; configuration validation uses the same limit.</summary>
    public const int MinSecretLength = 32;

    /// <summary>The MQTT username of a vehicle: its ID in the canonical lower-case "D" format.</summary>
    public static string Username(Guid vehicleId) => vehicleId.ToString("D", CultureInfo.InvariantCulture);

    /// <summary><c>Base64Url(HMACSHA256(secret, username))</c>: 43 URL-safe characters.</summary>
    public static string DerivePassword(string provisioningSecret, Guid vehicleId)
    {
        ArgumentNullException.ThrowIfNull(provisioningSecret);
        if (provisioningSecret.Length < MinSecretLength)
        {
            throw new ArgumentException(
                $"The provisioning secret must be at least {MinSecretLength} characters.", nameof(provisioningSecret));
        }

        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(provisioningSecret), Encoding.UTF8.GetBytes(Username(vehicleId)));
        return Base64Url.EncodeToString(mac);
    }
}
