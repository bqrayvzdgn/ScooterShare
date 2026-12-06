using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.Modules.Zones.Domain;

/// <summary>
/// A GBFS geofencing zone: an area with an ordered list of rules (ARCHITECTURE.md §6).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Priority"/> is the zone's place in the file: where zones overlap, the smaller number wins (GBFS: "the
/// earlier polygon takes precedence"). A zone outside <see cref="ValidFrom"/>..<see cref="ValidTo"/> does not count.
/// </para>
/// <para>
/// The polygon itself is not part of the domain model: CLAUDE.md keeps NetTopologySuite types in Infrastructure, and
/// every question about the shape ("is this point inside?") is answered by PostGIS anyway. Infrastructure stores it
/// next to the zone as a shadow property (K26).
/// </para>
/// </remarks>
internal sealed class Zone : AggregateRoot<ZoneId>
{
    /// <summary>Also the width of the database column.</summary>
    public const int MaxNameLength = 200;

    /// <summary>An IETF BCP 47 tag such as <c>tr</c> or <c>en-US</c>.</summary>
    public const int MaxLanguageLength = 35;

    private readonly List<ZoneRule> _rules = [];

    private Zone(ZoneId id, string name, string nameLanguage, int priority, DateTimeOffset? validFrom, DateTimeOffset? validTo)
        : base(id)
    {
        Name = name;
        NameLanguage = nameLanguage;
        Priority = priority;
        ValidFrom = validFrom;
        ValidTo = validTo;
    }

    /// <summary>The first entry of the GBFS <c>name</c> translations.</summary>
    public string Name { get; private set; }

    public string NameLanguage { get; private set; }

    public int Priority { get; private set; }

    /// <summary>GBFS <c>start</c>; null means "always".</summary>
    public DateTimeOffset? ValidFrom { get; private set; }

    /// <summary>GBFS <c>end</c>; null means "no end".</summary>
    public DateTimeOffset? ValidTo { get; private set; }

    /// <summary>In file order; see <see cref="ZoneRule.Position"/>.</summary>
    public IReadOnlyList<ZoneRule> Rules => _rules;

    public static Result<Zone> Create(
        string name, string nameLanguage, int priority, DateTimeOffset? validFrom, DateTimeOffset? validTo, IReadOnlyList<GeofencingRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength || string.IsNullOrWhiteSpace(nameLanguage) || nameLanguage.Length > MaxLanguageLength)
        {
            return ZonesErrors.InvalidName;
        }

        if (priority < 0)
        {
            return ZonesErrors.InvalidPriority;
        }

        if (validFrom is not null && validTo is not null && validFrom >= validTo)
        {
            return ZonesErrors.InvalidValidity;
        }

        if (rules.Any(r => r.MaximumSpeedKph is < 0))
        {
            return ZonesErrors.InvalidSpeed;
        }

        var zone = new Zone(ZoneId.New(), trimmed, nameLanguage, priority, validFrom, validTo);
        zone._rules.AddRange(rules.Select((rule, position) => new ZoneRule(position, rule)));
        return zone;
    }

    /// <summary>
    /// The rule for vehicles of <paramref name="vehicleTypeId"/>: the first one in <see cref="Rules"/> that names the
    /// type or names no type at all (GBFS: "the earlier rule takes precedence"). Null when no rule fits; then the zone
    /// does not apply to that type.
    /// </summary>
    public GeofencingRule? RuleFor(Guid vehicleTypeId) =>
        _rules.OrderBy(r => r.Position).Select(r => r.ToRule()).FirstOrDefault(r => r.AppliesTo(vehicleTypeId));

    /// <summary>Whether the zone counts at <paramref name="at"/> (GBFS: inactive zones are left out of precedence).</summary>
    public bool IsActiveAt(DateTimeOffset at) => (ValidFrom is null || at >= ValidFrom) && (ValidTo is null || at < ValidTo);
}
