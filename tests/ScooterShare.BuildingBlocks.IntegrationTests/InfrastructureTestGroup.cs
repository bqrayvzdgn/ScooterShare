using ScooterShare.TestInfrastructure;

namespace ScooterShare.BuildingBlocks.IntegrationTests;

/// <summary>All tests in this collection share one PostgreSQL and one RabbitMQ container.</summary>
[CollectionDefinition(Name)]
public sealed class InfrastructureTestGroup : ICollectionFixture<InfrastructureFixture>
{
    public const string Name = "Infrastructure";
}
