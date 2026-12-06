using Microsoft.EntityFrameworkCore;
using ScooterShare.Telemetry.Infrastructure;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>
/// Writes to <c>telemetry.telemetry_points</c>, the partitioned history table (one partition per day, §10).
/// </summary>
/// <remarks>
/// The table is not an EF entity: it is append-only, partitioned and written in bulk. One statement inserts the whole
/// batch: each column travels as one array parameter and <c>unnest</c> turns the arrays back into rows, so 500 points
/// cost one round trip and no SQL is built from strings. <c>ON CONFLICT DO NOTHING</c> on the primary key
/// <c>(vehicle_id, epoch, seq, device_ts)</c> makes a redelivered message a no-op.
/// </remarks>
internal static class TelemetryPointsTable
{
    /// <summary>Inserts the batch and returns how many rows were new (the rest were duplicates).</summary>
    public static Task<int> InsertAsync(TelemetryDbContext db, IReadOnlyList<IngestedTelemetry> batch, CancellationToken cancellationToken)
    {
        var vehicleIds = batch.Select(b => b.VehicleId).ToArray();
        var epochs = batch.Select(b => b.Payload.Epoch).ToArray();
        var seqs = batch.Select(b => b.Payload.Seq).ToArray();
        var deviceTs = batch.Select(b => b.Payload.Ts.ToUniversalTime()).ToArray();
        var receivedAt = batch.Select(b => b.ReceivedAt.ToUniversalTime()).ToArray();
        var lons = batch.Select(b => b.Payload.Lon).ToArray();
        var lats = batch.Select(b => b.Payload.Lat).ToArray();
        var accuracies = batch.Select(b => b.Payload.AccM).ToArray();
        var speeds = batch.Select(b => b.Payload.SpeedKph).ToArray();
        var headings = batch.Select(b => (short?)b.Payload.Heading).ToArray();
        var batteries = batch.Select(b => (short)b.Payload.BatteryPct).ToArray();
        var locked = batch.Select(b => b.Payload.Locked).ToArray();

        // NetTopologySuite/PostGIS axis order: ST_MakePoint(x = longitude, y = latitude), SRID 4326 = WGS84 (GPS).
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO telemetry.telemetry_points
                (vehicle_id, epoch, seq, device_ts, received_at, location, accuracy_m, speed_kph, heading, battery_pct, locked)
            SELECT u.vehicle_id, u.epoch, u.seq, u.device_ts, u.received_at,
                   ST_SetSRID(ST_MakePoint(u.lon, u.lat), 4326), u.accuracy_m, u.speed_kph, u.heading, u.battery_pct, u.locked
            FROM unnest({vehicleIds}, {epochs}, {seqs}, {deviceTs}, {receivedAt}, {lons}, {lats},
                        {accuracies}, {speeds}, {headings}, {batteries}, {locked})
                 AS u(vehicle_id, epoch, seq, device_ts, received_at, lon, lat, accuracy_m, speed_kph, heading, battery_pct, locked)
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
    }
}
