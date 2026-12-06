using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Telemetry.Commands;
using ScooterShare.Telemetry.Contracts.Commands;
using ScooterShare.Telemetry.Infrastructure;

namespace ScooterShare.Telemetry.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>telemetry.device-command-requested</c>. Stores the command as <c>pending</c>; <see cref="CommandDispatcher"/>
/// publishes it on its next pass.
/// </summary>
/// <remarks>
/// If this message arrives twice, the Inbox skips the second copy. A second message with the same
/// <c>CommandId</c> but a new event ID (the sender retried on its own) finds the row and is ignored too, so a command
/// is stored, and delivered, once.
/// </remarks>
internal sealed partial class DeviceCommandRequestedConsumer : IdempotentConsumer<DeviceCommandRequested, TelemetryDbContext>
{
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DeviceCommandRequestedConsumer> _logger;

    public DeviceCommandRequestedConsumer(TelemetryDbContext dbContext, TimeProvider timeProvider, ILogger<DeviceCommandRequestedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task HandleAsync(DeviceCommandRequested message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!DeviceCommandTypes.All.Contains(message.Type)
            || (message.Type == DeviceCommandTypes.SetSpeedLimit && message.MaxKph is not > 0))
        {
            // A programming error in the sender; the sender's own deadline (e.g. the unlock sweeper) handles it.
            TelemetryService.CommandsRefused.Add(1, new KeyValuePair<string, object?>("reason", "invalid"));
            LogInvalid(_logger, message.CommandId, message.Type);
            return;
        }

        if (await DbContext.DeviceCommands.AnyAsync(c => c.Id == message.CommandId, cancellationToken))
        {
            LogDuplicate(_logger, message.CommandId);
            return;
        }

        // MassTransit continues the sender's trace in this consume activity; keep it for the MQTT publish.
        DbContext.DeviceCommands.Add(DeviceCommand.Request(
            message.CommandId,
            message.VehicleId,
            message.Type,
            message.MaxKph,
            message.ExpiresAt,
            message.CorrelationId,
            Activity.Current?.Id,
            _timeProvider.GetUtcNow()));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignoring invalid command {CommandId} of type {Type}")]
    private static partial void LogInvalid(ILogger logger, Guid commandId, string type);

    [LoggerMessage(Level = LogLevel.Information, Message = "Command {CommandId} is already known; ignoring the repeat")]
    private static partial void LogDuplicate(ILogger logger, Guid commandId);
}
