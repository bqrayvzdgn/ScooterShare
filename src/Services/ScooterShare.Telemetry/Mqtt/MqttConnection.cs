using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Packets;

namespace ScooterShare.Telemetry.Mqtt;

/// <summary>
/// One MQTT client connection that comes back by itself. This is the only place with reconnect logic
/// (CLAUDE.md: MQTTnet 5 has no managed client): the Dynamic Security client and the ingestion subscriber both use it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="EnsureConnectedAsync"/> connects if needed and subscribes again, so a caller that only publishes
/// (the admin client) simply calls it before each command. A subscriber must keep listening even when nobody calls
/// it, so it runs <see cref="MaintainAsync"/>, which checks the connection every <c>reconnectDelay</c>.
/// </para>
/// <para>
/// A failed connect throws to the caller; nothing here blocks forever.
/// </para>
/// </remarks>
internal sealed partial class MqttConnection : IAsyncDisposable
{
    private readonly string _name;
    private readonly MqttClientOptions _clientOptions;
    private readonly IReadOnlyList<MqttTopicFilter> _subscriptions;
    private readonly TimeSpan _reconnectDelay;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private volatile bool _subscribed;

    public MqttConnection(
        string name,
        MqttClientOptions clientOptions,
        IReadOnlyList<MqttTopicFilter> subscriptions,
        TimeSpan reconnectDelay,
        TimeProvider timeProvider,
        ILogger logger)
    {
        _name = name;
        _clientOptions = clientOptions;
        _subscriptions = subscriptions;
        _reconnectDelay = reconnectDelay;
        _timeProvider = timeProvider;
        _logger = logger;
        Client = new MqttClientFactory().CreateMqttClient();
    }

    /// <summary>The underlying client; attach message handlers to <c>ApplicationMessageReceivedAsync</c> before connecting.</summary>
    public IMqttClient Client { get; }

    /// <summary>
    /// Options for a Telemetry client. A <paramref name="persistentSession"/> makes the broker keep the session for that
    /// long after a disconnect and queue QoS 1 messages for it; without one every connect starts clean.
    /// </summary>
    public static MqttClientOptions CreateOptions(MqttOptions options, string clientId, string username, string password, TimeSpan? persistentSession = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        var builder = new MqttClientOptionsBuilder()
            .WithTcpServer(options.Host, options.Port)
            .WithClientId(clientId)
            .WithCredentials(username, password)
            .WithProtocolVersion(MqttProtocolVersion.V500);

        builder = persistentSession is { } expiry
            ? builder.WithCleanStart(false).WithSessionExpiryInterval((uint)expiry.TotalSeconds)
            : builder.WithCleanStart();
        return builder.Build();
    }

    /// <summary>Connected and every subscription granted: messages for this client are being delivered.</summary>
    public bool IsReady => _subscribed && Client.IsConnected;

    public async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (Client.IsConnected)
        {
            return;
        }

        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (Client.IsConnected)
            {
                return;
            }

            _subscribed = false;
            var result = await Client.ConnectAsync(_clientOptions, cancellationToken);
            if (result.ResultCode != MqttClientConnectResultCode.Success)
            {
                throw new InvalidOperationException($"The broker refused the {_name} connection: {result.ResultCode}.");
            }

            // Subscribe after every (re)connect: a clean session forgets subscriptions, and repeating one on a
            // persistent session is harmless.
            if (_subscriptions.Count > 0)
            {
                var subscribe = new MqttClientSubscribeOptionsBuilder();
                foreach (var filter in _subscriptions)
                {
                    subscribe.WithTopicFilter(filter);
                }

                var subscribed = await Client.SubscribeAsync(subscribe.Build(), cancellationToken);
                var refused = subscribed.Items.FirstOrDefault(i => i.ResultCode > MqttClientSubscribeResultCode.GrantedQoS2);
                if (refused is not null)
                {
                    throw new InvalidOperationException($"The broker refused the {_name} subscription to '{refused.TopicFilter.Topic}': {refused.ResultCode}.");
                }
            }

            _subscribed = true;
            LogConnected(_logger, _name, result.IsSessionPresent);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    /// <summary>Keeps the connection up until cancelled, reconnecting whenever it has dropped.</summary>
    public async Task MaintainAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await EnsureConnectedAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Broker down, service user not created yet, refused subscription: try again shortly.
                LogConnectFailed(_logger, ex, _name, _reconnectDelay);
            }

            await Task.Delay(_reconnectDelay, _timeProvider, cancellationToken);
        }
    }

    public async Task<MqttClientPublishResult> PublishAsync(MqttApplicationMessage message, CancellationToken cancellationToken)
    {
        await EnsureConnectedAsync(cancellationToken);
        return await Client.PublishAsync(message, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (Client.IsConnected)
        {
            // A normal DISCONNECT; a persistent session stays on the broker until it expires.
            await Client.DisconnectAsync();
        }

        Client.Dispose();
        _connectLock.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "MQTT {Connection} connection up; broker kept the earlier session: {SessionPresent}")]
    private static partial void LogConnected(ILogger logger, string connection, bool sessionPresent);

    [LoggerMessage(Level = LogLevel.Warning, Message = "MQTT {Connection} connection failed; retrying in {Delay}")]
    private static partial void LogConnectFailed(ILogger logger, Exception exception, string connection, TimeSpan delay);
}
