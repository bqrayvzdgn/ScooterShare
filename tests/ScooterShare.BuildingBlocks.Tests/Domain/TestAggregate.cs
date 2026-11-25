using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.BuildingBlocks.Tests.Domain;

internal readonly record struct TestId(Guid Value) : IStronglyTypedId<TestId>
{
    public static TestId From(Guid value) => new(value);

    public static TestId New() => new(Guid.CreateVersion7());
}

internal sealed record TestRenamed(TestId Id, string Name, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed class TestAggregate : AggregateRoot<TestId>
{
    public TestAggregate(TestId id, string name)
        : base(id)
    {
        Name = name;
    }

    public string Name { get; private set; }

    public Result Rename(string name, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("test.name_required", "Name is required.");
        }

        Name = name;
        Raise(new TestRenamed(Id, name, now));
        return Result.Success();
    }
}

internal sealed class OtherAggregate : AggregateRoot<TestId>
{
    public OtherAggregate(TestId id)
        : base(id)
    {
    }
}
