using System.Buffers;
using System.Text.Json;
using System.Threading.Channels;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Packets;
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
/// <para>
/// Commands (2.7) arrive on the scooter's own <c>commands</c> topic. The session is persistent, so a command sent
/// while the scooter is briefly offline is delivered on reconnect. Each command runs at most once
/// (<see cref="CommandProcessor"/>) and is answered on <c>commands/ack</c> with the same <c>traceparent</c>.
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
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Lock _gate = new();
    private readonly Channel<MqttApplicationMessage> _commands = Channel.CreateUnbounded<MqttApplicationMessage>(new UnboundedChannelOptions { SingleReader = true });
    private CancellationTokenSource? _runCancellation;
    private Task? _run;
    private Task? _commandLoop;
    private long _seq;
    private bool _bootAnnounced;
    private int _acksToDrop;
    private int _commandsExecuted;
    private int _heading = Random.Shared.Next(0, 360);
    private double _speedKph;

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
        _client.ApplicationMessageReceivedAsync += args =>
        {
            // Hand over to the command loop: publishing the ack from inside this callback would wait on the client's
            // own receive path. The PUBACK goes out when this returns; the command is safe in memory, and if the
            // scooter dies first, the cloud's resend brings it back.
            _commands.Writer.TryWrite(args.ApplicationMessage);
            return Task.CompletedTask;
        };
    }

    public DeviceState State { get; }

    public Guid VehicleId => State.VehicleId;

    public bool IsConnected => _client.IsConnected;

    /// <summary>Commands that actually changed something on the scooter (repeats and refusals not counted).</summary>
    public int CommandsExecuted => Volatile.Read(ref _commandsExecuted);

    /// <summary>Test hook (§16 "drop this ack"): the next <paramref name="count"/> command answers are not sent.</summary>
    public void DropNextAcks(int count) => Interlocked.Exchange(ref _acksToDrop, count);

    /// <summary>Starts the device loop in the background: connect, announce, then report every parked interval.</summary>
    public void Start()
    {
        if (_run is not null)
        {
            throw new InvalidOperationException($"Device {VehicleId} is already running.");
        }

        _runCancellation = new CancellationTokenSource();
        _run = RunAsync(_runCancellation.Token);
        _commandLoop = ProcessCommandsAsync(_runCancellation.Token);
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
    public Task PublishTelemetryAsync(CancellationToken cancellationToken)
    {
        TelemetryPayload payload;
        lock (_gate)
        {
            payload = new TelemetryPayload
            {
                V = MqttPayloads.CurrentVersion,
                Epoch = State.Epoch,
                Seq = NextSeq(),
                Ts = _timeProvider.GetUtcNow(),
                Lat = State.Lat,
                Lon = State.Lon,
                AccM = _options.GpsAccuracyM,
                SpeedKph = State.Locked ? 0 : _speedKph,
                Heading = State.Locked ? null : _heading,
                BatteryPct = State.BatteryPct,
                Locked = State.Locked,
            };
        }

        return PublishAsync(MqttTopics.Telemetry(VehicleId), MqttPayloads.Serialize(payload), retain: false, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_runCancellation is not null)
        {
            await _runCancellation.CancelAsync();
            await _run!;
            await _commandLoop!;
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
        _wake.Dispose();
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
                    if (Ride())
                    {
                        wait = _options.TripInterval;
                    }

                    await PublishTelemetryAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // Broker down, refused login, a dropped link: never stop the device, try again shortly.
                    LogTickFailed(_logger, ex, VehicleId, _options.ReconnectDelay);
                    wait = _options.ReconnectDelay;
                }

                await WaitForNextTickAsync(wait, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    /// <summary>Sleeps until the next report, or less if a lock change needs an immediate one.</summary>
    private async Task WaitForNextTickAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        using var tick = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var delay = Task.Delay(wait, _timeProvider, tick.Token);
        var wake = _wake.WaitAsync(tick.Token);
        await Task.WhenAny(delay, wake);
        await tick.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>On a trip, moves the scooter along its heading for one trip interval. Returns true while riding.</summary>
    private bool Ride()
    {
        lock (_gate)
        {
            if (State.Locked)
            {
                _speedKph = 0;
                return false;
            }

            var max = Math.Min(_options.TripMaxSpeedKph, State.MaxKph ?? int.MaxValue);
            var min = Math.Min(_options.TripMinSpeedKph, max);
            _speedKph = min + (Random.Shared.NextDouble() * (max - min));
            _heading = (_heading + Random.Shared.Next(-20, 21) + 360) % 360;

            var metres = _speedKph / 3.6 * _options.TripInterval.TotalSeconds;
            var radians = _heading * Math.PI / 180;
            State.Lat += metres * Math.Cos(radians) / MetresPerDegreeLat;
            State.Lon += metres * Math.Sin(radians) / (MetresPerDegreeLat * Math.Cos(State.Lat * Math.PI / 180));
            return true;
        }
    }

    private async Task ProcessCommandsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var message in _commands.Reader.ReadAllAsync(cancellationToken))
            {
                try
                {
                    await HandleCommandAsync(message, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // A malformed command or a dropped link while answering: the cloud resends, and a repeat is safe.
                    LogCommandFailed(_logger, ex, VehicleId);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    private async Task HandleCommandAsync(MqttApplicationMessage message, CancellationToken cancellationToken)
    {
        CommandPayload? command;
        try
        {
            command = MqttPayloads.Deserialize<CommandPayload>(message.Payload.ToArray());
        }
        catch (JsonException ex)
        {
            LogCommandFailed(_logger, ex, VehicleId);
            return;
        }

        if (command is null)
        {
            return;
        }

        bool executed;
        bool lockChanged;
        ProcessedCommand outcome;
        lock (_gate)
        {
            var wasLocked = State.Locked;
            outcome = CommandProcessor.Process(command, State, _timeProvider.GetUtcNow(), _options.RememberedCommands, out executed);
            lockChanged = wasLocked != State.Locked;
        }

        if (executed)
        {
            Interlocked.Increment(ref _commandsExecuted);
            LogCommandExecuted(_logger, VehicleId, command.Type, command.CommandId);
        }

        if (lockChanged && _wake.CurrentCount == 0)
        {
            _wake.Release(); // report the new lock state now, and switch between parked and trip intervals
        }

        var drop = Volatile.Read(ref _acksToDrop) > 0
            ? Interlocked.Decrement(ref _acksToDrop) >= 0
            : Random.Shared.NextDouble() < _options.AckDropRate;
        if (drop)
        {
            LogAckDropped(_logger, VehicleId, command.CommandId);
            return;
        }

        if (_options.AckDelay > TimeSpan.Zero)
        {
            await Task.Delay(_options.AckDelay, _timeProvider, cancellationToken);
        }

        await PublishAckAsync(outcome, message.UserProperties, cancellationToken);
    }

    private async Task PublishAckAsync(ProcessedCommand outcome, IReadOnlyCollection<MqttUserProperty>? requestProperties, CancellationToken cancellationToken)
    {
        var ack = new CommandAckPayload
        {
            V = MqttPayloads.CurrentVersion,
            Epoch = State.Epoch,
            Seq = NextSeq(),
            CommandId = outcome.CommandId,
            Result = outcome.Result,
            Reason = outcome.Reason,
            Ts = _timeProvider.GetUtcNow(),
        };
        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(MqttTopics.CommandAckFor(VehicleId))
            .WithPayload(MqttPayloads.Serialize(ack))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce);

        // Echo the trace context so the ack joins the command's trace (§11).
        var traceParent = requestProperties?.FirstOrDefault(p => p.Name == MqttPayloads.TraceParentProperty);
        if (traceParent is not null)
        {
            builder = builder.WithUserProperty(traceParent.Name, traceParent.ValueBuffer);
        }

        await EnsureConnectedAsync(cancellationToken);
        await _client.PublishAsync(builder.Build(), cancellationToken);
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
                // Persistent session: QoS 1 commands sent while the scooter is offline wait on the broker.
                .WithCleanStart(false)
                .WithSessionExpiryInterval((uint)_options.SessionExpiry.TotalSeconds)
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

            // Repeating the subscription on a kept session is harmless; on a new session it is required.
            await _client.SubscribeAsync(
                new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter(new MqttTopicFilterBuilder().WithTopic(MqttTopics.CommandsFor(VehicleId)).WithAtLeastOnceQoS().Build())
                    .Build(),
                cancellationToken);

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

    private const double MetresPerDegreeLat = 111_320;

    private long NextSeq() => Interlocked.Increment(ref _seq);

    private static byte[] StatusPayloadBytes(bool online) =>
        MqttPayloads.Serialize(new StatusPayload { V = MqttPayloads.CurrentVersion, Online = online });

    [LoggerMessage(Level = LogLevel.Information, Message = "Scooter {VehicleId} connected (epoch {Epoch})")]
    private static partial void LogConnected(ILogger logger, Guid vehicleId, long epoch);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scooter {VehicleId} could not reach the broker; retrying in {Delay}")]
    private static partial void LogTickFailed(ILogger logger, Exception exception, Guid vehicleId, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scooter {VehicleId}: the broker refused a message to {Topic} ({ReasonCode})")]
    private static partial void LogPublishRefused(ILogger logger, Guid vehicleId, string topic, MqttClientPublishReasonCode reasonCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scooter {VehicleId} ran {Type} command {CommandId}")]
    private static partial void LogCommandExecuted(ILogger logger, Guid vehicleId, string type, Guid commandId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scooter {VehicleId} could not handle a command")]
    private static partial void LogCommandFailed(ILogger logger, Exception exception, Guid vehicleId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scooter {VehicleId} drops the ack for command {CommandId} (chaos)")]
    private static partial void LogAckDropped(ILogger logger, Guid vehicleId, Guid commandId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Scooter {VehicleId} could not say goodbye; the broker will publish its Last Will")]
    private static partial void LogGoodbyeFailed(ILogger logger, Exception exception, Guid vehicleId);
}
