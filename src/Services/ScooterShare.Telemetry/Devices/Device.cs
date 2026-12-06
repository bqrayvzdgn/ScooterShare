using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Telemetry.Contracts.Devices;

namespace ScooterShare.Telemetry.Devices;

/// <summary>
/// A scooter as Telemetry knows it: its broker identity and where its message stream stands.
/// </summary>
/// <remarks>
/// <para>
/// The password is not stored: it is derived from the vehicle ID (K21) and the broker keeps its own salted hash.
/// </para>
/// <para>
/// Ordering uses only <c>(epoch, seq)</c>, never the device clock (§9.5): <see cref="LastEpoch"/>/<see cref="LastSeq"/>
/// mark the newest message seen, and an older one is stored in the history but changes nothing here.
/// </para>
/// </remarks>
internal sealed class Device : AggregateRoot<Guid>
{
    /// <summary>Also the width of the database column; a canonical GUID string is 36 characters.</summary>
    public const int MaxUsernameLength = 64;

    private Device(Guid id, string mqttUsername, DateTimeOffset registeredAt, DateTimeOffset provisionedAt)
        : base(id)
    {
        MqttUsername = mqttUsername;
        RegisteredAt = registeredAt;
        ProvisionedAt = provisionedAt;
    }

    public Guid VehicleId => Id;

    public string MqttUsername { get; private set; }

    /// <summary>When Fleet registered the vehicle (the event's <c>OccurredAt</c>).</summary>
    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>When the broker last accepted this device's credentials.</summary>
    public DateTimeOffset ProvisionedAt { get; private set; }

    /// <summary>Boot counter of the newest message seen; null until the first report.</summary>
    public long? LastEpoch { get; private set; }

    /// <summary>Per-boot counter of the newest message seen.</summary>
    public long? LastSeq { get; private set; }

    /// <summary>The last position published to the monolith (<c>VehiclePositionChanged</c>); the throttle compares against it.</summary>
    public double? LastReportedLat { get; private set; }

    public double? LastReportedLon { get; private set; }

    /// <summary>Device time of the last published position.</summary>
    public DateTimeOffset? LastReportedAt { get; private set; }

    public bool? LastReportedLocked { get; private set; }

    public static Device Provisioned(Guid vehicleId, DateTimeOffset registeredAt, DateTimeOffset provisionedAt) =>
        new(vehicleId, DeviceCredentials.Username(vehicleId), registeredAt, provisionedAt);

    public void MarkProvisioned(DateTimeOffset provisionedAt) => ProvisionedAt = provisionedAt;

    /// <summary>
    /// Takes one accepted report. Returns false for a report older than the newest one seen (it belongs to history
    /// only). For the newest report it decides whether the monolith needs to hear about it (§7.1) and, if so, raises
    /// <see cref="DevicePositionReported"/>.
    /// </summary>
    public bool RecordTelemetry(TelemetryReading reading, PositionPublishPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(policy);

        if (LastEpoch is { } epoch && LastSeq is { } seq && (reading.Epoch, reading.Seq).CompareTo((epoch, seq)) <= 0)
        {
            return false;
        }

        LastEpoch = reading.Epoch;
        LastSeq = reading.Seq;

        if (ShouldPublish(reading, policy))
        {
            LastReportedLat = reading.Lat;
            LastReportedLon = reading.Lon;
            LastReportedAt = reading.DeviceTs;
            LastReportedLocked = reading.Locked;
            Raise(new DevicePositionReported(Id, reading));
        }

        return true;
    }

    private bool ShouldPublish(TelemetryReading reading, PositionPublishPolicy policy)
    {
        if (LastReportedLat is not { } lat || LastReportedLon is not { } lon || LastReportedAt is not { } at)
        {
            return true; // the first position
        }

        if (LastReportedLocked != reading.Locked)
        {
            return true; // a trip started or ended: Fleet needs the position at that moment
        }

        return reading.Locked
            ? GeoDistance.Metres(lat, lon, reading.Lat, reading.Lon) > policy.ParkedMoveThresholdM
            : reading.DeviceTs - at >= policy.TripPublishInterval;
    }
}

/// <summary>One validated telemetry report, in domain terms.</summary>
internal sealed record TelemetryReading(
    long Epoch,
    long Seq,
    DateTimeOffset DeviceTs,
    double Lat,
    double Lon,
    double AccuracyM,
    double SpeedKph,
    int BatteryPct,
    bool Locked);

/// <summary>When a new position is worth telling the monolith (ARCHITECTURE.md §7.1); values come from options.</summary>
internal sealed record PositionPublishPolicy(TimeSpan TripPublishInterval, double ParkedMoveThresholdM);

/// <summary>Raised when the throttle lets a position through; mapped to <c>VehiclePositionChanged</c>.</summary>
internal sealed record DevicePositionReported(Guid VehicleId, TelemetryReading Reading) : IDomainEvent
{
    public DateTimeOffset OccurredAt => Reading.DeviceTs;
}
