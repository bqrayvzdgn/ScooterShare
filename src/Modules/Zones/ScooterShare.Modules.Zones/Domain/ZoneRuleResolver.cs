namespace ScooterShare.Modules.Zones.Domain;

/// <summary>The rule that applies at a point, and where it came from.</summary>
/// <param name="Zone">The zone whose rule applied; null when the global rules (or nothing) applied.</param>
/// <param name="Rule">Null only when nothing is configured at all.</param>
internal sealed record ResolvedRule(Zone? Zone, GeofencingRule? Rule);

/// <summary>
/// GBFS precedence (ARCHITECTURE.md §6), with no geometry involved: the caller has already found the zones that
/// cover the point. Pure, so every precedence case is a plain unit test.
/// </summary>
internal static class ZoneRuleResolver
{
    /// <summary>
    /// Walks <paramref name="coveringZones"/> by priority (smaller first) and takes the first active zone with a rule
    /// for the vehicle type. A zone without such a rule does not apply to that type, so the walk continues. If no
    /// zone applies, the first fitting <paramref name="globalRules"/> entry does (GBFS <c>global_rules</c>).
    /// </summary>
    public static ResolvedRule Resolve(
        IEnumerable<Zone> coveringZones, IReadOnlyList<GeofencingRule> globalRules, Guid vehicleTypeId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(coveringZones);
        ArgumentNullException.ThrowIfNull(globalRules);

        foreach (var zone in coveringZones.Where(z => z.IsActiveAt(at)).OrderBy(z => z.Priority))
        {
            if (zone.RuleFor(vehicleTypeId) is { } rule)
            {
                return new ResolvedRule(zone, rule);
            }
        }

        return new ResolvedRule(null, globalRules.FirstOrDefault(r => r.AppliesTo(vehicleTypeId)));
    }
}
