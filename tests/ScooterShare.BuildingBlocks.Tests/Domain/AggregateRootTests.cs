using Microsoft.Extensions.Time.Testing;

namespace ScooterShare.BuildingBlocks.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class AggregateRootTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Rename_WhenValid_RaisesDomainEvent()
    {
        // Arrange
        var aggregate = new TestAggregate(TestId.New(), "old");

        // Act
        var result = aggregate.Rename("new", _time.GetUtcNow());

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var raised = aggregate.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<TestRenamed>();
        raised.Name.ShouldBe("new");
        raised.OccurredAt.ShouldBe(_time.GetUtcNow());
    }

    [Fact]
    public void Rename_WhenInvalid_ReturnsFailureAndRaisesNothing()
    {
        // Arrange
        var aggregate = new TestAggregate(TestId.New(), "old");

        // Act
        var result = aggregate.Rename(" ", _time.GetUtcNow());

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("test.name_required");
        aggregate.Name.ShouldBe("old");
        aggregate.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void DequeueDomainEvents_AfterRaising_ReturnsEventsOnceAndClears()
    {
        // Arrange
        var aggregate = new TestAggregate(TestId.New(), "a");
        aggregate.Rename("b", _time.GetUtcNow());
        aggregate.Rename("c", _time.GetUtcNow());

        // Act
        var first = aggregate.DequeueDomainEvents();
        var second = aggregate.DequeueDomainEvents();

        // Assert
        first.Count.ShouldBe(2);
        second.ShouldBeEmpty();
        aggregate.DomainEvents.ShouldBeEmpty();
    }
}
