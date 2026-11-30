namespace ScooterShare.Modules.Identity.IntegrationTests;

/// <summary>All Identity API tests share one running host (and therefore one PostgreSQL and one RabbitMQ container).</summary>
[CollectionDefinition(Name)]
public sealed class IdentityApiTestGroup : ICollectionFixture<IdentityApiFixture>
{
    public const string Name = "IdentityApi";
}
