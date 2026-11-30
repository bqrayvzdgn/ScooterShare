using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ScooterShare.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Applies a module's pending EF Core migrations while the host starts, before the Outbox processor and
/// the HTTP server begin using the tables. Each module migrates its own schema independently.
/// </summary>
public sealed class ModuleMigrationService<TContext>(IServiceScopeFactory scopeFactory) : IHostedService
    where TContext : ModuleDbContext
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public static class ModuleMigrationExtensions
{
    /// <summary>
    /// Runs the module's migrations at startup. Hosted services start in registration order, so call this
    /// <b>before</b> <c>AddModuleDbContext</c>, whose Outbox processor needs the tables to exist.
    /// </summary>
    public static IServiceCollection AddModuleMigrations<TContext>(this IServiceCollection services)
        where TContext : ModuleDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHostedService<ModuleMigrationService<TContext>>();
        return services;
    }
}
