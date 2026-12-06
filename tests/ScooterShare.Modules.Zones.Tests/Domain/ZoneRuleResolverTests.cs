using ScooterShare.Modules.Zones.Domain;

namespace ScooterShare.Modules.Zones.Tests.Domain;

/// <summary>GBFS precedence without geometry (ARCHITECTURE.md §6): zone priority, rule order, vehicle type, validity.</summary>
[Trait("Category", "Unit")]
public sealed class ZoneRuleResolverTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Scooter = Guid.CreateVersion7();
    private static readonly Guid Bike = Guid.CreateVersion7();

    [Fact]
    public void Resolve_WhenZonesOverlap_SmallerPriorityWins()
    {
        // Arrange: given out of order on purpose
        var general = NewZone("service area", priority: 3, Rule(maxKph: 25));
        var slow = NewZone("slow zone", priority: 1, Rule(maxKph: 10));

        // Act
        var resolved = ZoneRuleResolver.Resolve([general, slow], [Rule()], Scooter, Now);

        // Assert
        resolved.Zone.ShouldBe(slow);
        resolved.Rule!.MaximumSpeedKph.ShouldBe(10);
    }

    [Fact]
    public void Resolve_WhenAZoneHasATypeSpecificRuleFirst_ThatRuleWinsForThatTypeOnly()
    {
        // Arrange: GBFS — the earlier rule takes precedence
        var zone = NewZone("park", priority: 0, Rule(maxKph: 6, types: [Bike]), Rule(maxKph: 15));

        // Act
        var bike = ZoneRuleResolver.Resolve([zone], [Rule()], Bike, Now);
        var scooter = ZoneRuleResolver.Resolve([zone], [Rule()], Scooter, Now);

        // Assert
        bike.Rule!.MaximumSpeedKph.ShouldBe(6);
        scooter.Rule!.MaximumSpeedKph.ShouldBe(15);
    }

    [Fact]
    public void Resolve_WhenTheHigherZoneHasNoRuleForTheType_FallsToTheNextZone()
    {
        // Arrange
        var bikesOnly = NewZone("bike lane", priority: 0, Rule(rideThrough: false, types: [Bike]));
        var general = NewZone("service area", priority: 1, Rule(maxKph: 25));

        // Act
        var resolved = ZoneRuleResolver.Resolve([bikesOnly, general], [Rule()], Scooter, Now);

        // Assert
        resolved.Zone.ShouldBe(general);
    }

    [Theory]
    [InlineData(-2, -1, false)] // ended an hour ago
    [InlineData(0, 1, true)] // starts exactly now: inclusive
    [InlineData(1, 2, false)] // has not started yet
    [InlineData(-2, 0, false)] // ends exactly now: exclusive
    public void Resolve_WhenZoneIsOutsideItsValidity_IgnoresIt(int fromHours, int toHours, bool expectActive)
    {
        // Arrange
        var timed = Zone.Create("event", "en", 0, Now.AddHours(fromHours), Now.AddHours(toHours), [Rule(rideEnd: false)]).Value;

        // Act
        var resolved = ZoneRuleResolver.Resolve([timed], [Rule()], Scooter, Now);

        // Assert
        (resolved.Zone is not null).ShouldBe(expectActive);
    }

    [Fact]
    public void Resolve_WhenNoZoneApplies_UsesTheFirstFittingGlobalRule()
    {
        // Arrange
        GeofencingRule[] global = [Rule(rideEnd: true, types: [Bike]), Rule(rideEnd: false)];

        // Act
        var resolved = ZoneRuleResolver.Resolve([], global, Scooter, Now);

        // Assert
        resolved.Zone.ShouldBeNull();
        resolved.Rule.ShouldBe(global[1]);
    }

    [Fact]
    public void Resolve_WhenNothingIsConfigured_ReturnsNoRule()
    {
        // Act
        var resolved = ZoneRuleResolver.Resolve([], [], Scooter, Now);

        // Assert
        resolved.Rule.ShouldBeNull();
    }

    private static Zone NewZone(string name, int priority, params GeofencingRule[] rules) =>
        Zone.Create(name, "en", priority, validFrom: null, validTo: null, rules).Value;

    private static GeofencingRule Rule(int? maxKph = null, bool rideEnd = true, bool rideThrough = true, Guid[]? types = null) =>
        new(types ?? [], RideStartAllowed: true, rideEnd, rideThrough, maxKph, StationParking: false);
}
