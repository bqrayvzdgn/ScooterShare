using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ScooterShare.Modules.Fleet.Seeding;

/// <summary>
/// Runs <see cref="FleetSeeder"/> once while the host starts, when <see cref="FleetSeedOptions.Enabled"/> is on.
/// Registered after the migrations, so the tables exist.
/// </summary>
internal sealed class FleetSeedService(IServiceScopeFactory scopeFactory, IOptions<FleetSeedOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
