using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.BuildingBlocks.Tests.Contracts;

[Trait("Category", "Unit")]
public sealed class IntegrationEventTests
{
    [Fact]
    public void New_Event_HasUniqueVersion7IdAndVersionOne()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

        // Act
        var a = new SomethingHappened { OccurredAt = now };
        var b = new SomethingHappened { OccurredAt = now };

        // Assert
        a.EventId.ShouldNotBe(b.EventId);
        a.EventId.Version.ShouldBe(7);
        a.Version.ShouldBe(1);
    }

    private sealed record SomethingHappened : IntegrationEvent;
}
