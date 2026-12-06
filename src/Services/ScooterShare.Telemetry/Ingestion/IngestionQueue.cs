using System.Threading.Channels;
using Microsoft.Extensions.Options;
using MQTTnet;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>
/// A received MQTT message waiting to be written. <see cref="Telemetry"/> is null for an invalid message: it is still
/// queued so that its MQTT acknowledgement goes out in arrival order (MQTT 5 requires PUBACKs in order).
/// </summary>
internal sealed record PendingMessage(IngestedTelemetry? Telemetry, MqttApplicationMessageReceivedEventArgs Delivery);

/// <summary>The bounded hand-over between the MQTT receive loop and the batch writer.</summary>
internal sealed class IngestionQueue(IOptions<IngestionOptions> options)
{
    private readonly Channel<PendingMessage> _channel = Channel.CreateBounded<PendingMessage>(
        new BoundedChannelOptions(options.Value.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true,
        });

    public ChannelReader<PendingMessage> Reader => _channel.Reader;

    public ValueTask EnqueueAsync(PendingMessage message, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(message, cancellationToken);
}
