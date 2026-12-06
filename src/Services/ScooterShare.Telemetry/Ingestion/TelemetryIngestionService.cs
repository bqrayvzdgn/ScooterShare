using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Mqtt;
using ScooterShare.Telemetry.Provisioning;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>
/// Listens to every scooter's <c>telemetry</c> topic and hands each message to <see cref="TelemetryBatchWriter"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Shared subscription</b> (<c>$share/telemetry/...</c>): with several Telemetry replicas the broker gives each
/// message to only one member of the group, so the replicas split the load instead of each getting everything.
/// </para>
/// <para>
/// <b>Persistent session</b>: the connection asks the broker to keep its session after a disconnect. While Telemetry
/// is down (a deploy, a crash), the broker queues the scooters' QoS 1 messages and delivers them on reconnect.
/// </para>
/// <para>
/// <b>Manual acknowledgement</b> (K24): MQTTnet would normally send the PUBACK as soon as this handler returns. Here
/// the PUBACK waits until the batch writer has committed the message to PostgreSQL. If the process dies before that,
/// the broker never got the PUBACK and delivers the message again; the table's primary key absorbs the duplicate.
/// </para>
/// </remarks>
internal sealed partial class TelemetryIngestionService(
    IngestionQueue queue,
    IngestionState state,
    IOptions<MqttOptions> mqttOptions,
    TimeProvider timeProvider,
    ILogger<TelemetryIngestionService> logger,
    ILogger<MqttConnection> connectionLogger) : BackgroundService
{
    public static readonly string Subscription =
        $"$share/{BrokerAccessPolicy.SharedSubscriptionGroup}/{MqttTopics.Root}/+/telemetry";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = mqttOptions.Value;
        await using var connection = new MqttConnection(
            "ingestion",
            MqttConnection.CreateOptions(settings, settings.IngestClientId, settings.ServiceUsername, settings.ServicePassword, settings.IngestSessionExpiry),
            [new MqttTopicFilterBuilder().WithTopic(Subscription).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build()],
            settings.ReconnectDelay,
            timeProvider,
            connectionLogger);

        connection.Client.ApplicationMessageReceivedAsync += args => OnMessageAsync(args, stoppingToken);
        state.Attach(connection);

        try
        {
            await connection.MaintainAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down; unacknowledged messages stay with the broker and come back after the restart.
        }
        finally
        {
            state.Detach();
        }
    }

    private async Task OnMessageAsync(MqttApplicationMessageReceivedEventArgs args, CancellationToken stoppingToken)
    {
        args.AutoAcknowledge = false;
        var message = args.ApplicationMessage;
        TelemetryService.MessagesReceived.Add(1);

        var invalidReason = TelemetryMessageValidator.Validate(message.Topic, message.Payload, timeProvider.GetUtcNow(), out var telemetry);
        if (invalidReason is not null)
        {
            TelemetryService.InvalidMessages.Add(1, new KeyValuePair<string, object?>("reason", invalidReason));
            LogInvalid(logger, message.Topic, invalidReason);
        }

        try
        {
            await queue.EnqueueAsync(new PendingMessage(telemetry, args), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: no PUBACK, so the broker redelivers after the restart.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dropping an invalid message on {Topic} ({Reason})")]
    private static partial void LogInvalid(ILogger logger, string topic, string reason);
}
