using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ScooterShare.Modules.Zones.Import;

namespace ScooterShare.Modules.Zones.Seeding;

/// <summary>
/// Imports the sample Kadıköy zones (embedded <c>kadikoy-geofencing-zones.json</c>) while the host starts, when
/// <see cref="ZonesSeedOptions.Enabled"/> is on. Registered after the migrations, so the tables exist.
/// </summary>
internal sealed partial class ZonesSeedService(IServiceScopeFactory scopeFactory, IOptions<ZonesSeedOptions> options, ILogger<ZonesSeedService> logger) : IHostedService
{
    public const string ResourceName = "ScooterShare.Modules.Zones.Seeding.kadikoy-geofencing-zones.json";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ZoneImporter>().ImportAsync(await ReadSampleAsync(cancellationToken), cancellationToken);
        if (result.IsFailure)
        {
            // The sample ships with the code, so this is a bug in the file; start anyway, without zones.
            LogSeedFailed(logger, result.Error!.Message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public static async Task<byte[]> ReadSampleAsync(CancellationToken cancellationToken)
    {
        await using var stream = typeof(ZonesSeedService).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' is missing.");
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The sample zones could not be imported: {Reason}")]
    private static partial void LogSeedFailed(ILogger logger, string reason);
}
