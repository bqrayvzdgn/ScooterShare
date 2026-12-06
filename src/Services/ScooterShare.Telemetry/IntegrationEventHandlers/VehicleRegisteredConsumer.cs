using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.Telemetry.Devices;
using ScooterShare.Telemetry.Infrastructure;
using ScooterShare.Telemetry.IntegrationEventHandlers.Contracts;
using ScooterShare.Telemetry.Provisioning;

namespace ScooterShare.Telemetry.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>telemetry.vehicle-registered</c>. A new vehicle gets an MQTT user on the broker (username = vehicle ID,
/// password derived from it, role <c>device</c>) and a row in <c>devices</c>.
/// </summary>
/// <remarks>
/// The broker call and the database write cannot share a transaction, so the order matters. The broker goes first:
/// if the database write then fails, the Inbox row rolls back too, MassTransit redelivers, and the second
/// <c>createClient</c> finds the user and overwrites it with the same values. If the message arrives twice after a
/// success, the Inbox skips it; even without the Inbox, both steps are "create or overwrite", so the result is the same.
/// </remarks>
internal sealed partial class VehicleRegisteredConsumer : IdempotentConsumer<VehicleRegistered, TelemetryDbContext>
{
    private readonly BrokerAccessManager _brokerAccess;
    private readonly DeviceProvisioningOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<VehicleRegisteredConsumer> _logger;

    public VehicleRegisteredConsumer(
        TelemetryDbContext dbContext,
        BrokerAccessManager brokerAccess,
        IOptions<DeviceProvisioningOptions> options,
        TimeProvider timeProvider,
        ILogger<VehicleRegisteredConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _brokerAccess = brokerAccess;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task HandleAsync(VehicleRegistered message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var username = DeviceCredentials.Username(message.VehicleId);
        var password = DeviceCredentials.DerivePassword(_options.ProvisioningSecret, message.VehicleId);
        await _brokerAccess.EnsureClientAsync(username, password, "Scooter", [BrokerAccessPolicy.DeviceRole], cancellationToken);

        var now = _timeProvider.GetUtcNow();
        var device = await DbContext.Devices.SingleOrDefaultAsync(d => d.VehicleId == message.VehicleId, cancellationToken);
        if (device is null)
        {
            DbContext.Devices.Add(Device.Provisioned(message.VehicleId, message.OccurredAt, now));
        }
        else
        {
            device.MarkProvisioned(now);
        }

        TelemetryService.DevicesProvisioned.Add(1);
        LogProvisioned(_logger, message.VehicleId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Device {VehicleId} provisioned on the MQTT broker")]
    private static partial void LogProvisioned(ILogger logger, Guid vehicleId);
}
