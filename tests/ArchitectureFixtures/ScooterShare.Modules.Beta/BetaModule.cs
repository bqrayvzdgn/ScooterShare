using ScooterShare.Modules.Beta.Contracts;

namespace ScooterShare.Modules.Beta;

/// <summary>A module that follows every rule: only the registration class is public.</summary>
public static class BetaModule
{
    // A property, not a const: a const would be inlined and the assembly reference would disappear.
    public static string Name => "beta";

    internal static BetaThingHappened Sample(DateTimeOffset now) => new() { OccurredAt = now };
}

internal sealed class BetaInternalService(string prefix)
{
    public string Describe() => prefix + BetaModule.Name;
}
