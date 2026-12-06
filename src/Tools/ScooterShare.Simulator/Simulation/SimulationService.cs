using Microsoft.Extensions.Options;
using ScooterShare.Simulator.Devices;
using ScooterShare.Telemetry.Contracts.Devices;

namespace ScooterShare.Simulator.Simulation;

/// <summary>
/// Keeps one <see cref="ScooterDevice"/> running per provisioned scooter: asks Telemetry for the device list every
/// <see cref="SimulatorOptions.DiscoveryInterval"/> and boots the new ones, up to <see cref="SimulatorOptions.MaxDevices"/>.
/// </summary>
internal sealed partial class SimulationService(
    TelemetryDevicesClient devicesClient,
    DeviceStateStore stateStore,
    IOptions<SimulatorOptions> options,
    IOptions<ScooterDeviceOptions> deviceOptions,
    TimeProvider timeProvider,
    ILoggerFactory loggerFactory,
    ILogger<SimulationService> logger) : BackgroundService
{
    private readonly Dictionary<Guid, ScooterDevice> _devices = [];

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        foreach (var device in _devices.Values)
        {
            await stateStore.SaveAsync(device.State, cancellationToken);
            await device.DisposeAsync();
        }

        _devices.Clear();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var provisioned = await devicesClient.GetDevicesAsync(stoppingToken);
                foreach (var device in provisioned.Where(d => !_devices.ContainsKey(d.VehicleId)).Take(settings.MaxDevices - _devices.Count))
                {
                    await BootAsync(device.VehicleId, settings, stoppingToken);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException
                || (ex is TaskCanceledException && !stoppingToken.IsCancellationRequested))
            {
                // Telemetry is still starting or briefly down; the devices that already run keep running.
                LogDiscoveryFailed(logger, ex, settings.TelemetryBaseUrl, settings.DiscoveryInterval);
            }

            await Task.Delay(settings.DiscoveryInterval, timeProvider, stoppingToken);
        }
    }

    private async Task BootAsync(Guid vehicleId, SimulatorOptions settings, CancellationToken cancellationToken)
    {
        var state = await stateStore.BootAsync(vehicleId, () => NewState(vehicleId, settings), cancellationToken);
        var device = new ScooterDevice(
            state,
            DeviceCredentials.DerivePassword(settings.ProvisioningSecret, vehicleId),
            deviceOptions.Value,
            timeProvider,
            loggerFactory.CreateLogger<ScooterDevice>());

        _devices.Add(vehicleId, device);
        device.Start();
        LogBooted(logger, vehicleId, state.Epoch, _devices.Count);
    }

    private static DeviceState NewState(Guid vehicleId, SimulatorOptions settings)
    {
        var (lat, lon) = StartingPositions.RandomPointInDisc(settings.CenterLat, settings.CenterLon, settings.SpreadM, Random.Shared);
        return new DeviceState { VehicleId = vehicleId, Lat = lat, Lon = lon, BatteryPct = Random.Shared.Next(40, 101) };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scooter {VehicleId} booted (epoch {Epoch}); {DeviceCount} scooters running")]
    private static partial void LogBooted(ILogger logger, Guid vehicleId, long epoch, int deviceCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the device list from {TelemetryBaseUrl}; retrying in {Delay}")]
    private static partial void LogDiscoveryFailed(ILogger logger, Exception exception, Uri? telemetryBaseUrl, TimeSpan delay);
}
