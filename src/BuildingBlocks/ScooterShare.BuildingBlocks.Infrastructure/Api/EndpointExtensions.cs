using System.Reflection;
using Microsoft.AspNetCore.Routing;

namespace ScooterShare.BuildingBlocks.Infrastructure.Api;

public static class EndpointExtensions
{
    /// <summary>Maps every <see cref="IEndpoint"/> implementation found in <paramref name="assembly"/>.</summary>
    public static IEndpointRouteBuilder MapEndpointsFromAssembly(this IEndpointRouteBuilder app, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var endpointTypes = assembly.DefinedTypes
            .Where(t => t is { IsAbstract: false, IsInterface: false } && t.IsAssignableTo(typeof(IEndpoint)))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);

        foreach (var type in endpointTypes)
        {
            var endpoint = (IEndpoint)Activator.CreateInstance(type, nonPublic: true)!;
            endpoint.MapEndpoint(app);
        }

        return app;
    }
}
