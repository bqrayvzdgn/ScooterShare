namespace ScooterShare.Telemetry.Contracts.Commands;

/// <summary>The commands a scooter understands (ARCHITECTURE.md §11), as they travel in events and payloads.</summary>
public static class DeviceCommandTypes
{
    public const string Unlock = "unlock";
    public const string Lock = "lock";

    /// <summary>Needs <c>maxKph</c>.</summary>
    public const string SetSpeedLimit = "set_speed_limit";

    public const string Beep = "beep";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Unlock, Lock, SetSpeedLimit, Beep };
}

/// <summary>The <c>result</c> of a command acknowledgement.</summary>
public static class DeviceCommandResults
{
    public const string Ok = "ok";
    public const string Rejected = "rejected";

    public static bool IsKnown(string? result) => result is Ok or Rejected;
}

/// <summary>Well-known <c>reason</c> values of a rejected command (the list is open; devices may send others).</summary>
public static class DeviceCommandRejections
{
    /// <summary>The command reached the device after its <c>expiresAt</c>; it was not executed.</summary>
    public const string Expired = "expired";

    public const string UnknownType = "unknown_type";

    public const string InvalidArguments = "invalid_arguments";
}
