using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;

namespace ScooterShare.Telemetry.Mqtt;

/// <summary>A broker answer to one Dynamic Security command. <see cref="Error"/> is null on success.</summary>
internal sealed record DynamicSecurityResponse(string Command, string? Error, JsonElement? Data)
{
    public bool IsSuccess => Error is null;
}

/// <summary>
/// Talks to Mosquitto's Dynamic Security plugin, which manages users ("clients"), roles and ACLs while the broker runs.
/// </summary>
/// <remarks>
/// <para>
/// MQTT in one paragraph: clients connect to a broker over TCP and either <b>publish</b> a message to a topic
/// (<c>v1/scooters/42/telemetry</c>) or <b>subscribe</b> to a topic filter (<c>v1/scooters/+/telemetry</c>, where
/// <c>+</c> matches one level and <c>#</c> the rest). The broker forwards each message to every matching subscriber.
/// There are no queues as in RabbitMQ: a subscriber that is not connected misses the message (unless it has a
/// persistent session). QoS 1 means "at least once": the broker confirms each publish with a PUBACK, and in MQTT 5
/// that PUBACK carries a reason code, e.g. <c>NotAuthorized</c> when an ACL forbids the topic.
/// </para>
/// <para>
/// Dynamic Security is administered over MQTT itself: a JSON command is published to
/// <c>$CONTROL/dynamic-security/v1</c> and the broker answers on <c>.../response</c>. The plugin echoes our
/// <c>correlationData</c>, which is how an answer is matched to the waiting caller. Only the admin user may use
/// these topics.
/// </para>
/// <para>
/// Reconnecting lives here and nowhere else (CLAUDE.md; MQTTnet 5 has no managed client): every command first
/// checks the connection and reconnects if it dropped. A failed reconnect throws, so the caller (a consumer, the
/// bootstrap loop) retries later; nothing here blocks forever.
/// </para>
/// </remarks>
internal sealed partial class DynamicSecurityClient : IAsyncDisposable
{
    public const string RequestTopic = "$CONTROL/dynamic-security/v1";
    public const string ResponseTopic = RequestTopic + "/response";

    private readonly MqttOptions _options;
    private readonly ILogger<DynamicSecurityClient> _logger;
    private readonly IMqttClient _client;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<DynamicSecurityResponse>> _pending = new(StringComparer.Ordinal);

    // Unique per process: two Telemetry replicas with the same client id would keep disconnecting each other.
    private readonly string _clientId = $"telemetry-admin-{Guid.CreateVersion7():N}";

    public DynamicSecurityClient(IOptions<MqttOptions> options, ILogger<DynamicSecurityClient> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _logger = logger;
        _client = new MqttClientFactory().CreateMqttClient();
        _client.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;
    }

    /// <summary>Sends one command and waits for its answer. Broker-side errors come back in the response, not as exceptions.</summary>
    /// <exception cref="TimeoutException">The broker did not answer within <see cref="MqttOptions.CommandTimeout"/>.</exception>
    public async Task<DynamicSecurityResponse> ExecuteAsync(JsonObject command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await EnsureConnectedAsync(cancellationToken);

        var correlationId = Guid.CreateVersion7().ToString("N");
        command["correlationData"] = correlationId;
        var waiter = new TaskCompletionSource<DynamicSecurityResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[correlationId] = waiter;
        try
        {
            var payload = new JsonObject { ["commands"] = new JsonArray(command) }.ToJsonString();
            var message = new MqttApplicationMessageBuilder()
                .WithTopic(RequestTopic)
                .WithPayload(payload)
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();
            await _client.PublishAsync(message, cancellationToken);

            return await waiter.Task.WaitAsync(_options.CommandTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            TelemetryService.BrokerCommandFailures.Add(1);
            throw;
        }
        finally
        {
            _pending.TryRemove(correlationId, out _);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_client.IsConnected)
        {
            await _client.DisconnectAsync();
        }

        _client.Dispose();
        _connectLock.Dispose();
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_client.IsConnected)
        {
            return;
        }

        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (_client.IsConnected)
            {
                return;
            }

            var options = new MqttClientOptionsBuilder()
                .WithTcpServer(_options.Host, _options.Port)
                .WithClientId(_clientId)
                .WithCredentials(_options.AdminUsername, _options.AdminPassword)
                .WithProtocolVersion(MQTTnet.Formatter.MqttProtocolVersion.V500)
                .WithCleanStart()
                .Build();
            await _client.ConnectAsync(options, cancellationToken);

            // Subscribe again after every (re)connect: a clean-start session forgets earlier subscriptions.
            var subscription = new MqttClientSubscribeOptionsBuilder()
                .WithTopicFilter(ResponseTopic, MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();
            await _client.SubscribeAsync(subscription, cancellationToken);

            LogConnected(_logger, _options.Host, _options.Port);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs args)
    {
        if (args.ApplicationMessage.Topic != ResponseTopic)
        {
            return Task.CompletedTask;
        }

        try
        {
            using var document = JsonDocument.Parse(args.ApplicationMessage.Payload);
            foreach (var response in document.RootElement.GetProperty("responses").EnumerateArray())
            {
                if (!response.TryGetProperty("correlationData", out var correlation)
                    || correlation.GetString() is not { } correlationId
                    || !_pending.TryGetValue(correlationId, out var waiter))
                {
                    continue; // an answer to another admin client, or one we stopped waiting for
                }

                var error = response.TryGetProperty("error", out var e) ? e.GetString() : null;
                JsonElement? data = response.TryGetProperty("data", out var d) ? d.Clone() : null;
                waiter.TrySetResult(new DynamicSecurityResponse(response.GetProperty("command").GetString() ?? string.Empty, error, data));
            }
        }
        catch (JsonException ex)
        {
            // A malformed answer must not take the client down; the waiting caller times out and retries.
            LogMalformedResponse(_logger, ex);
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Connected to the MQTT broker {Host}:{Port} as Dynamic Security admin")]
    private static partial void LogConnected(ILogger logger, string host, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignoring a malformed Dynamic Security response")]
    private static partial void LogMalformedResponse(ILogger logger, Exception exception);
}
