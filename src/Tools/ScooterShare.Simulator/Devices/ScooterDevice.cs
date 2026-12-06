using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

namespace ScooterShare.Simulator.Devices;

/// <summary>
/// One virtual scooter: connects to the broker with its own credentials, announces itself and reports its position
/// periodically, exactly as the firmware contract in ARCHITECTURE.md §11 describes.
/// </summary>
/// <remarks>
/// <para>
/// Public because integration and end-to-end tests drive it directly (§16: "drop this ack").
/// </para>
/// <para>
/// Two MQTT features carry the online/offline signal. <b>Retained</b>: the broker stores the last message of a topic
/// and gives it to every later subscriber, so <c>status</c> always answers "online right now?". <b>Last Will</b>: at
/// connect time the device leaves a message with the broker; if the connection dies without a clean DISCONNECT
/// (power loss, tunnel), the broker publishes it for the device. Together they make <c>status</c> correct even when
/// the device cannot speak for itself (§9.4).
/// </para>
/// <para>
/// Reconnecting lives in <see cref="RunAsync"/> and nowhere else: each tick first makes sure the connection is up.
/// </para>
/// </remarks>
public sealed partial class ScooterDevice : IAsyncDisposable
{
    private readonly string _password;
    private readonly ScooterDeviceOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly IMqttClient _client;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private CancellationTokenSource? _runCancellation;
    private Task? _run;
    private long _seq;
    private bool _bootAnnounced;

    public ScooterDevice(DeviceState state, string password, ScooterDeviceOptions options, TimeProvider timeProvider, ILogger<ScooterDevice> logger)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentNullException.ThrowIfNull(options);

        State = state;
        _password = password;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _client = new MqttClientFactory().CreateMqttClient();
    }

    public DeviceState State { get; }

    public Guid VehicleId => State.VehicleId;

    public bool IsConnected => _client.IsConnected;

    /// <summary>Starts the device loop in the background: connect, announce, then report every parked interval.</summary>
    public void Start()
    {
        if (_run is not null)
        {
            throw new InvalidOperationException($"Device {VehicleId} is already running.");
        }

        _runCancellation = new CancellationTokenSource();
        _run = RunAsync(_runCancellation.Token);
    }

    /// <summary>
    /// Drops the connection the way a dead battery or a tunnel would. MQTT 5 lets a client end the session with
    /// reason "disconnect with will message", so the broker publishes the Last Will just as for a lost link.
    /// The device loop reconnects at its next tick.
    /// </summary>
    public Task SimulateConnectionLossAsync(CancellationToken cancellationToken) =>
        _client.DisconnectAsync(
            new MqttClientDisconnectOptionsBuilder().WithReason(MqttClientDisconnectOptionsReason.DisconnectWithWillMessage).Build(),
            cancellationToken);

    /// <summary>Publishes one position report now.</summary>
    public Task PublishTelemetryAsync(CancellationToken cancellationToken) =>
        PublishAsync(
            MqttTopics.Telemetry(VehicleId),
            MqttPayloads.Serialize(new TelemetryPayload
            {
                V = MqttPayloads.CurrentVersion,
                Epoch = State.Epoch,
                Seq = NextSeq(),
                Ts = _timeProvider.GetUtcNow(),
                Lat = State.Lat,
                Lon = State.Lon,
                AccM = _options.GpsAccuracyM,
                SpeedKph = 0,
                BatteryPct = State.BatteryPct,
                Locked = true,
            }),
            retain: false,
            cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_runCancellation is not null)
        {
            await _runCancellation.CancelAsync();
            await _run!;
            _runCancellation.Dispose();
        }

        if (_client.IsConnected)
        {
            // A clean DISCONNECT discards the Last Will, so a device that switches off on purpose says goodbye itself.
            try
            {
                await PublishStatusAsync(online: false, CancellationToken.None);
                await _client.DisconnectAsync();
            }
            catch (MQTTnet.Exceptions.MqttCommunicationException ex)
            {
                LogGoodbyeFailed(_logger, ex, VehicleId);
            }
        }

        _client.Dispose();
        _connectLock.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var wait = _options.ParkedInterval;
                try
                {
                    await EnsureConnectedAsync(cancellationToken);
                    await PublishTelemetryAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // Broker down, refused login, a dropped link: never stop the device, try again shortly.
                    LogTickFailed(_logger, ex, VehicleId, _options.ReconnectDelay);
                    wait = _options.ReconnectDelay;
                }

                await Task.Delay(wait, _timeProvider, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping.
        }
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
                .WithTcpServer(_options.MqttHost, _options.MqttPort)
                // A fixed client ID per scooter: the broker recognises the device again after a reconnect.
                .WithClientId($"scooter-{VehicleId:D}")
                .WithCredentials(DeviceCredentials.Username(VehicleId), _password)
                .WithProtocolVersion(MqttProtocolVersion.V500)
                .WithKeepAlivePeriod(_options.KeepAlive)
                .WithCleanStart()
                .WithWillTopic(MqttTopics.Status(VehicleId))
                .WithWillPayload(StatusPayloadBytes(online: false))
                .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .WithWillRetain()
                .Build();

            var result = await _client.ConnectAsync(options, cancellationToken);
            if (result.ResultCode != MqttClientConnectResultCode.Success)
            {
                throw new InvalidOperationException($"The broker refused scooter {VehicleId}: {result.ResultCode}.");
            }

            await PublishStatusAsync(online: true, cancellationToken);
            if (!_bootAnnounced)
            {
                await PublishBootAsync(cancellationToken);
                _bootAnnounced = true;
            }

            LogConnected(_logger, VehicleId, State.Epoch);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private Task PublishStatusAsync(bool online, CancellationToken cancellationToken) =>
        PublishAsync(MqttTopics.Status(VehicleId), StatusPayloadBytes(online), retain: true, cancellationToken);

    private Task PublishBootAsync(CancellationToken cancellationToken) =>
        PublishAsync(
            MqttTopics.Events(VehicleId),
            MqttPayloads.Serialize(new DeviceEventPayload
            {
                V = MqttPayloads.CurrentVersion,
                Epoch = State.Epoch,
                Seq = NextSeq(),
                Ts = _timeProvider.GetUtcNow(),
                Type = DeviceEventTypes.Boot,
            }),
            retain: false,
            cancellationToken);

    private async Task PublishAsync(string topic, byte[] payload, bool retain, CancellationToken cancellationToken)
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(retain)
            .Build();

        // QoS 1: the broker confirms with a PUBACK; in MQTT 5 a refused message comes back as a reason code.
        var result = await _client.PublishAsync(message, cancellationToken);
        if (result.ReasonCode is not (MqttClientPublishReasonCode.Success or MqttClientPublishReasonCode.NoMatchingSubscribers))
        {
            LogPublishRefused(_logger, VehicleId, topic, result.ReasonCode);
        }
    }

    private long NextSeq() => Interlocked.Increment(ref _seq);

    private static byte[] StatusPayloadBytes(bool online) =>
        MqttPayloads.Serialize(new StatusPayload { V = MqttPayloads.CurrentVersion, Online = online });

    [LoggerMessage(Level = LogLevel.Information, Message = "Scooter {VehicleId} connected (epoch {Epoch})")]
    private static partial void LogConnected(ILogger logger, Guid vehicleId, long epoch);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scooter {VehicleId} could not reach the broker; retrying in {Delay}")]
    private static partial void LogTickFailed(ILogger logger, Exception exception, Guid vehicleId, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scooter {VehicleId}: the broker refused a message to {Topic} ({ReasonCode})")]
    private static partial void LogPublishRefused(ILogger logger, Guid vehicleId, string topic, MqttClientPublishReasonCode reasonCode);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Scooter {VehicleId} could not say goodbye; the broker will publish its Last Will")]
    private static partial void LogGoodbyeFailed(ILogger logger, Exception exception, Guid vehicleId);
}
