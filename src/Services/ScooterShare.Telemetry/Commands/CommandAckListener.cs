using System.Buffers;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Packets;
using ScooterShare.Telemetry.Contracts.Commands;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;
using ScooterShare.Telemetry.Infrastructure;
using ScooterShare.Telemetry.Ingestion;

namespace ScooterShare.Telemetry.Commands;

/// <summary>What happened to one ack; also the metric tag.</summary>
internal enum AckOutcome
{
    Recorded,
    Duplicate,
    Invalid,
    UnknownCommand,
    VehicleMismatch,
}

/// <summary>
/// Keeps the command connection up and turns each device answer into <c>DeviceCommandAcknowledged</c> (once per
/// command, through the Outbox). The MQTT ack goes out after the database commit, as for telemetry (K24).
/// </summary>
/// <remarks>
/// <b>Correlation:</b> the answer is matched by <c>commandId</c>, and the scooter in the topic must be the one the
/// command was sent to. The broker's ACL already stops a scooter from writing under another ID; checking the
/// command's own vehicle as well stops a (compromised) scooter from answering for a command that was not its own.
/// </remarks>
internal sealed partial class CommandAckListener(
    CommandGateway gateway,
    IServiceScopeFactory scopeFactory,
    IOptions<Mqtt.MqttOptions> mqttOptions,
    TimeProvider timeProvider,
    ILogger<CommandAckListener> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        gateway.Connection.Client.ApplicationMessageReceivedAsync += args => OnMessageAsync(args, stoppingToken);
        try
        {
            await gateway.Connection.MaintainAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping: unacknowledged answers stay with the broker.
        }
    }

    private async Task OnMessageAsync(MqttApplicationMessageReceivedEventArgs args, CancellationToken stoppingToken)
    {
        args.AutoAcknowledge = false;
        var message = args.ApplicationMessage;

        var parent = ActivityContext.TryParse(TraceParentOf(message), null, out var context) ? context : default;
        using var activity = TelemetryService.ActivitySource.StartActivity("command ack", ActivityKind.Consumer, parent);

        try
        {
            var outcome = await HandleUntilStoredAsync(message.Topic, message.Payload, stoppingToken);
            TelemetryService.CommandAcks.Add(1, new KeyValuePair<string, object?>("outcome", outcome.ToString()));
            activity?.SetTag("scootershare.ack_outcome", outcome.ToString());
            await args.AcknowledgeAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down before the commit: no PUBACK, the broker redelivers the answer.
        }
    }

    private async Task<AckOutcome> HandleUntilStoredAsync(string topic, ReadOnlySequence<byte> payload, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                return await HandleAsync(topic, payload, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Database down or a lost race on the row: try again; the device's answer must not be dropped.
                LogAckFailed(logger, ex, mqttOptions.Value.ReconnectDelay);
                await Task.Delay(mqttOptions.Value.ReconnectDelay, timeProvider, cancellationToken);
            }
        }
    }

    /// <summary>Validates and records one answer.</summary>
    private async Task<AckOutcome> HandleAsync(string topic, ReadOnlySequence<byte> payload, CancellationToken cancellationToken)
    {
        if (!TryParse(topic, payload, out var vehicleId, out var ack))
        {
            LogInvalidAck(logger, topic);
            return AckOutcome.Invalid;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TelemetryDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Lock the row: the dispatcher may be expiring this very command right now; whoever is second sees the result.
        var commandId = ack.CommandId;
        var command = await db.DeviceCommands
            .FromSql($"SELECT *, xmin FROM telemetry.device_commands WHERE command_id = {commandId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (command is null)
        {
            LogUnknownCommand(logger, ack.CommandId, vehicleId);
            return AckOutcome.UnknownCommand;
        }

        if (command.VehicleId != vehicleId)
        {
            LogVehicleMismatch(logger, ack.CommandId, vehicleId, command.VehicleId);
            return AckOutcome.VehicleMismatch;
        }

        if (!command.Acknowledge(ack.Result, ack.Reason, ack.Ts.ToUniversalTime(), timeProvider.GetUtcNow()))
        {
            return AckOutcome.Duplicate;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogAcknowledged(logger, command.CommandId, command.VehicleId, ack.Result);
        return AckOutcome.Recorded;
    }

    private static bool TryParse(string topic, ReadOnlySequence<byte> payload, out Guid vehicleId, out CommandAckPayload ack)
    {
        ack = null!;
        if (!topic.EndsWith("/" + MqttTopics.CommandAck, StringComparison.Ordinal)
            || !TelemetryMessageValidator.TryParseVehicleId(topic, out vehicleId))
        {
            vehicleId = Guid.Empty;
            return false;
        }

        try
        {
            var parsed = payload.IsSingleSegment
                ? MqttPayloads.Deserialize<CommandAckPayload>(payload.FirstSpan)
                : MqttPayloads.Deserialize<CommandAckPayload>(payload.ToArray());
            if (parsed is null
                || parsed.V != MqttPayloads.CurrentVersion
                || parsed.CommandId == Guid.Empty
                || !DeviceCommandResults.IsKnown(parsed.Result)
                || parsed.Ts == default
                || parsed.Epoch < 0
                || parsed.Seq < 0)
            {
                return false;
            }

            ack = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? TraceParentOf(MqttApplicationMessage message) =>
        message.UserProperties?.FirstOrDefault(p => p.Name == MqttPayloads.TraceParentProperty)?.ReadValueAsString();

    [LoggerMessage(Level = LogLevel.Information, Message = "Command {CommandId} for vehicle {VehicleId} answered: {Result}")]
    private static partial void LogAcknowledged(ILogger logger, Guid commandId, Guid vehicleId, string result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dropping an invalid command ack on {Topic}")]
    private static partial void LogInvalidAck(ILogger logger, string topic);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ack for unknown command {CommandId} from vehicle {VehicleId}")]
    private static partial void LogUnknownCommand(ILogger logger, Guid commandId, Guid vehicleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected ack for command {CommandId}: sent by vehicle {VehicleId}, but the command is for {CommandVehicleId}")]
    private static partial void LogVehicleMismatch(ILogger logger, Guid commandId, Guid vehicleId, Guid commandVehicleId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Recording a command ack failed; retrying in {Delay}")]
    private static partial void LogAckFailed(ILogger logger, Exception exception, TimeSpan delay);
}
