using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;
using ScooterShare.Telemetry.Mqtt;
using ScooterShare.Telemetry.Provisioning;

namespace ScooterShare.Telemetry.Commands;

/// <summary>
/// The command connection to the broker: publishes commands to <c>v1/scooters/{id}/commands</c> and receives the
/// answers on <c>$share/telemetry/v1/scooters/+/commands/ack</c> (handled by <see cref="CommandAckListener"/>).
/// </summary>
/// <remarks>
/// Its own client ID and persistent session (like ingestion, K24): acks that arrive while Telemetry restarts wait on
/// the broker instead of being lost. The scooter subscribes to its commands with a persistent session too, so a
/// command published while the scooter is briefly offline is delivered when it reconnects.
/// </remarks>
internal sealed class CommandGateway : IAsyncDisposable
{
    public static readonly string AckSubscription =
        $"$share/{BrokerAccessPolicy.SharedSubscriptionGroup}/{MqttTopics.Root}/+/{MqttTopics.CommandAck}";

    private readonly TimeProvider _timeProvider;

    public CommandGateway(IOptions<MqttOptions> mqttOptions, IOptions<CommandOptions> commandOptions, TimeProvider timeProvider, ILogger<MqttConnection> logger)
    {
        ArgumentNullException.ThrowIfNull(mqttOptions);
        ArgumentNullException.ThrowIfNull(commandOptions);
        var mqtt = mqttOptions.Value;
        _timeProvider = timeProvider;
        Connection = new MqttConnection(
            "commands",
            MqttConnection.CreateOptions(mqtt, commandOptions.Value.ClientId, mqtt.ServiceUsername, mqtt.ServicePassword, mqtt.IngestSessionExpiry),
            [new MqttTopicFilterBuilder().WithTopic(AckSubscription).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build()],
            mqtt.ReconnectDelay,
            timeProvider,
            logger);
    }

    public MqttConnection Connection { get; }

    /// <summary>
    /// Publishes one attempt of <paramref name="command"/> with QoS 1. The W3C <c>traceparent</c> rides along as an
    /// MQTT 5 user property, so the device's ack can continue the same trace (§11).
    /// </summary>
    /// <returns>False if the broker refused the message (e.g. an ACL problem); the dispatcher tries again later.</returns>
    public async Task<bool> PublishAsync(DeviceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var parent = ActivityContext.TryParse(command.TraceParent, null, out var context) ? context : default;
        using var activity = TelemetryService.ActivitySource.StartActivity("command publish", ActivityKind.Producer, parent);
        activity?.SetTag("messaging.system", "mqtt");
        activity?.SetTag("messaging.destination.name", MqttTopics.CommandsFor(command.VehicleId));
        activity?.SetTag("scootershare.command_id", command.CommandId);

        var payload = new CommandPayload
        {
            V = MqttPayloads.CurrentVersion,
            CommandId = command.CommandId,
            Type = command.Type,
            Args = new CommandArgs { MaxKph = command.MaxKph },
            IssuedAt = command.CreatedAt,
            ExpiresAt = command.ExpiresAt,
            TtlSeconds = (int)Math.Ceiling(Math.Max(0, (command.ExpiresAt - _timeProvider.GetUtcNow()).TotalSeconds)),
        };
        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(MqttTopics.CommandsFor(command.VehicleId))
            .WithPayload(MqttPayloads.Serialize(payload))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce);
        var traceParent = activity?.Id ?? command.TraceParent;
        if (traceParent is not null)
        {
            builder = builder.WithUserProperty(MqttPayloads.TraceParentProperty, Encoding.UTF8.GetBytes(traceParent).AsMemory());
        }

        var result = await Connection.PublishAsync(builder.Build(), cancellationToken);

        // NoMatchingSubscribers: the scooter has never subscribed (no session on the broker). Counted as an attempt;
        // the resend may find it, and otherwise the command expires as it should.
        return result.ReasonCode is MqttClientPublishReasonCode.Success or MqttClientPublishReasonCode.NoMatchingSubscribers;
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
