using MassTransit;
using ScooterShare.Modules.Beta;
using ScooterShare.Modules.Beta.Contracts;

namespace ScooterShare.Modules.Alpha;

/// <summary>A module that deliberately breaks the rules; the architecture tests must report each break.</summary>
public static class AlphaModule
{
    public static string DependsOn => BetaModule.Name; // uses Beta's implementation assembly
}

/// <summary>Violation 2: a public type besides the module registration class.</summary>
public sealed class AlphaLeakedService;

/// <summary>Violation 3: publishes directly instead of through the Outbox.</summary>
internal sealed class AlphaHandler(IPublishEndpoint publishEndpoint)
{
    public Task HandleAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        publishEndpoint.Publish(new BetaThingHappened { OccurredAt = now }, cancellationToken);
}
