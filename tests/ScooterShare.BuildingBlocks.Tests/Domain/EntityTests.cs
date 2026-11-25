namespace ScooterShare.BuildingBlocks.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class EntityTests
{
    [Fact]
    public void Equals_SameTypeAndId_AreEqual()
    {
        // Arrange
        var id = TestId.New();

        // Act
        var a = new TestAggregate(id, "a");
        var b = new TestAggregate(id, "b");

        // Assert
        (a == b).ShouldBeTrue();
        a.GetHashCode().ShouldBe(b.GetHashCode());
    }

    [Fact]
    public void Equals_DifferentIds_AreNotEqual()
    {
        // Act
        var a = new TestAggregate(TestId.New(), "a");
        var b = new TestAggregate(TestId.New(), "a");

        // Assert
        (a != b).ShouldBeTrue();
    }

    [Fact]
    public void Equals_SameIdDifferentEntityType_AreNotEqual()
    {
        // Arrange
        var id = TestId.New();

        // Act
        var a = new TestAggregate(id, "a");
        var b = new OtherAggregate(id);

        // Assert
        a.Equals(b).ShouldBeFalse();
    }

    [Fact]
    public void New_TwoIds_AreDistinctVersion7Guids()
    {
        // Act
        var first = TestId.New();
        var second = TestId.New();

        // Assert
        first.Value.Version.ShouldBe(7);
        first.ShouldNotBe(second);
    }
}
