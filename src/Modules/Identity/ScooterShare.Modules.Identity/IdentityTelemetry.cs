using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ScooterShare.Modules.Identity;

internal static class IdentityTelemetry
{
    public static readonly ActivitySource ActivitySource = new(IdentityModule.TelemetryName);

    private static readonly Meter Meter = new(IdentityModule.TelemetryName);

    public static readonly Counter<long> UsersRegistered = Meter.CreateCounter<long>(
        "identity.users.registered", unit: "{user}", description: "Accounts created.");

    public static readonly Counter<long> LoginsFailed = Meter.CreateCounter<long>(
        "identity.logins.failed", unit: "{login}", description: "Login attempts rejected (unknown e-mail or wrong password).");

    public static readonly Counter<long> RefreshTokenReuseDetected = Meter.CreateCounter<long>(
        "identity.refresh_tokens.reuse_detected", unit: "{token}", description: "An already-replaced refresh token was presented again.");
}
