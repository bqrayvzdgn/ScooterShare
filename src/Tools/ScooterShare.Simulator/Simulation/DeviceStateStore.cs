using System.Text.Json;
using Microsoft.Extensions.Options;
using ScooterShare.Simulator.Devices;

namespace ScooterShare.Simulator.Simulation;

/// <summary>
/// Each scooter's "flash memory": one JSON file per vehicle in <see cref="SimulatorOptions.StateDirectory"/>.
/// </summary>
/// <remarks>
/// The boot counter (<c>epoch</c>) must only ever grow, even across simulator restarts; otherwise Telemetry would take
/// fresh messages for old ones (§9.5). That is why it lives on disk and not in memory.
/// </remarks>
internal sealed partial class DeviceStateStore(IOptions<SimulatorOptions> options, TimeProvider timeProvider, ILogger<DeviceStateStore> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// Loads the scooter's state (or creates it with <paramref name="create"/>), counts one more boot and saves it.
    /// </summary>
    public async Task<DeviceState> BootAsync(Guid vehicleId, Func<DeviceState> create, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(create);

        var path = PathFor(vehicleId);
        var state = File.Exists(path) ? await TryLoadAsync(path, cancellationToken) : null;
        if (state is null)
        {
            state = create();
            if (File.Exists(path))
            {
                // The file was unreadable, so the last epoch is unknown. Wall-clock seconds are larger than any boot
                // count a real device reaches, which keeps the "epoch only grows" promise.
                state.Epoch = timeProvider.GetUtcNow().ToUnixTimeSeconds();
            }
        }

        state.Epoch++;
        await SaveAsync(state, cancellationToken);
        return state;
    }

    public async Task SaveAsync(DeviceState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);

        Directory.CreateDirectory(options.Value.StateDirectory);
        var path = PathFor(state.VehicleId);

        // Write a temporary file and move it over the old one: a crash mid-write never leaves a half-written state.
        var temporary = path + ".tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, state, JsonOptions, cancellationToken);
        }

        File.Move(temporary, path, overwrite: true);
    }

    private async Task<DeviceState?> TryLoadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<DeviceState>(stream, JsonOptions, cancellationToken);
        }
        catch (JsonException ex)
        {
            LogUnreadableState(logger, ex, path);
            return null;
        }
    }

    private string PathFor(Guid vehicleId) => Path.Combine(options.Value.StateDirectory, $"{vehicleId:D}.json");

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignoring the unreadable device state file {Path}")]
    private static partial void LogUnreadableState(ILogger logger, Exception exception, string path);
}
