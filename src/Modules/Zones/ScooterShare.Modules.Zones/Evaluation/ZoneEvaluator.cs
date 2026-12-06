using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Zones.Contracts;
using ScooterShare.Modules.Zones.Domain;
using ScooterShare.Modules.Zones.Infrastructure;

namespace ScooterShare.Modules.Zones.Evaluation;

/// <summary>
/// Answers <see cref="IZonesModuleApi.EvaluateAsync"/>: PostGIS finds the zones near the point, the domain applies
/// GBFS precedence (<see cref="ZoneRuleResolver"/>), and the end-of-ride tolerance is worked out here (K27).
/// </summary>
/// <remarks>
/// <para>
/// <c>geometry</c> vs <c>geography</c>: our columns are <c>geometry</c> in degrees, which is fast and fine for
/// "is the point inside?". A distance in metres needs <c>geography</c>, which measures on the globe:
/// <c>ST_Buffer(point::geography, 12)</c> is a real 12 m circle; the same call on <c>geometry</c> would draw a circle
/// 12 <i>degrees</i> wide. The circle is cast back to <c>geometry</c> so the GiST index on <c>geom</c> can be used.
/// </para>
/// <para>
/// End tolerance ("painting"): inside the circle, zones are laid down by priority; each takes the part of the circle
/// no earlier zone took. What no zone takes falls to the global rules. Ending is allowed if any painted part allows
/// it: 10 m outside the service area with 12 m accuracy is fine, 5 m inside a no-parking zone's edge too, but the
/// middle of that zone is not.
/// </para>
/// </remarks>
internal sealed partial class ZoneEvaluator(
    ZonesDbContext db,
    TimeProvider timeProvider,
    IOptions<ZonesEvaluationOptions> options,
    ILogger<ZoneEvaluator> logger) : IZonesModuleApi
{
    /// <summary>
    /// Overlay results carry floating-point crumbs; a shared edge must not count as "some of the circle". In square
    /// degrees, about 0.01 m² in Istanbul: far below anything a person can stand on.
    /// </summary>
    private const double MinOverlapAreaDeg2 = 1e-12;

    private const string CandidatesSql = """
        WITH input AS (
            SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326) AS pt
        ), circle AS (
            SELECT pt, CASE WHEN @tolerance > 0 THEN ST_Buffer(pt::geography, @tolerance)::geometry ELSE pt END AS area
            FROM input
        )
        SELECT z.id,
               ST_Covers(z.geom, circle.pt) AS covers_point,
               ST_AsBinary(ST_Intersection(z.geom, circle.area)) AS clipped,
               ST_AsBinary(circle.area) AS circle
        FROM zones.zones z, circle
        WHERE ST_Intersects(z.geom, circle.area)
        """;

    public async Task<ZoneRuleEvaluation> EvaluateAsync(GeoPoint point, double accuracyM, VehicleTypeId type, CancellationToken cancellationToken)
    {
        if (!double.IsFinite(accuracyM) || accuracyM < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(accuracyM), accuracyM, "Accuracy must be a non-negative number of metres.");
        }

        using var activity = ZonesTelemetry.ActivitySource.StartActivity("zones.evaluate");
        var tolerance = Math.Min(accuracyM, options.Value.EndToleranceMaxM);
        var now = timeProvider.GetUtcNow();

        var candidates = await FindCandidatesAsync(point, tolerance, cancellationToken);
        var ids = candidates.Select(c => c.ZoneId).ToList();
        var zones = await db.Zones.AsNoTracking().Where(z => ids.Contains(z.Id)).ToListAsync(cancellationToken);
        var globalRules = (await db.GlobalRules.AsNoTracking().OrderBy(r => r.Position).ToListAsync(cancellationToken))
            .Select(r => r.ToRule())
            .ToList();

        var covering = zones.Where(z => candidates.Any(c => c.ZoneId == z.Id && c.CoversPoint));
        var resolved = ZoneRuleResolver.Resolve(covering, globalRules, type.Value, now);

        ZoneRuleEvaluation evaluation;
        if (resolved.Rule is not { } rule)
        {
            LogNotConfigured(logger);
            evaluation = new ZoneRuleEvaluation
            {
                RideStartAllowed = true,
                RideEndAllowed = true,
                RideThroughAllowed = true,
                StationParking = false,
                Source = ZoneRuleSource.NotConfigured,
                EndToleranceM = tolerance,
            };
        }
        else
        {
            var endAllowed = rule.RideEndAllowed
                || (tolerance > 0 && EndAllowedWithinCircle(candidates, zones, globalRules, type.Value, now));
            evaluation = new ZoneRuleEvaluation
            {
                RideStartAllowed = rule.RideStartAllowed,
                RideEndAllowed = endAllowed,
                RideThroughAllowed = rule.RideThroughAllowed,
                MaximumSpeedKph = rule.MaximumSpeedKph,
                StationParking = rule.StationParking,
                Source = resolved.Zone is null ? ZoneRuleSource.Global : ZoneRuleSource.Zone,
                ZoneId = resolved.Zone?.Id.Value,
                ZoneName = resolved.Zone?.Name,
                EndToleranceM = tolerance,
            };
        }

        ZonesTelemetry.Evaluations.Add(1, new KeyValuePair<string, object?>("source", evaluation.Source.ToString()));
        return evaluation;
    }

    /// <summary>The painting described on the class: is ending allowed anywhere inside the tolerance circle?</summary>
    private static bool EndAllowedWithinCircle(
        IReadOnlyList<Candidate> candidates, List<Zone> zones, List<GeofencingRule> globalRules, Guid vehicleTypeId, DateTimeOffset now)
    {
        if (candidates.Count == 0)
        {
            return false; // nothing near: the global rule alone decides, and it already said no
        }

        Geometry unpainted = candidates[0].Circle;
        foreach (var zone in zones.Where(z => z.IsActiveAt(now)).OrderBy(z => z.Priority))
        {
            if (zone.RuleFor(vehicleTypeId) is not { } rule)
            {
                continue;
            }

            var area = candidates.First(c => c.ZoneId == zone.Id).Clipped;
            if (rule.RideEndAllowed && unpainted.Intersection(area).Area > MinOverlapAreaDeg2)
            {
                return true;
            }

            unpainted = unpainted.Difference(area);
        }

        return globalRules.FirstOrDefault(r => r.AppliesTo(vehicleTypeId)) is { RideEndAllowed: true }
            && unpainted.Area > MinOverlapAreaDeg2;
    }

    private async Task<List<Candidate>> FindCandidatesAsync(GeoPoint point, double tolerance, CancellationToken cancellationToken)
    {
        // Plain ADO.NET on EF's connection: the geometries come back as WKB and NetTopologySuite reads them, so no
        // keyless entity type or naming-convention mapping is needed for a query that only this class runs.
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = CandidatesSql;
            AddParameter(command, "lon", point.Lon);
            AddParameter(command, "lat", point.Lat);
            AddParameter(command, "tolerance", tolerance);

            var reader = new WKBReader();
            var candidates = new List<Candidate>();
            await using var rows = await command.ExecuteReaderAsync(cancellationToken);
            while (await rows.ReadAsync(cancellationToken))
            {
                candidates.Add(new Candidate(
                    new ZoneId(rows.GetGuid(0)),
                    rows.GetBoolean(1),
                    reader.Read(rows.GetFieldValue<byte[]>(2)),
                    reader.Read(rows.GetFieldValue<byte[]>(3))));
            }

            return candidates;
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static void AddParameter(DbCommand command, string name, double value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    /// <summary>A zone that touches the tolerance circle, clipped to it.</summary>
    private sealed record Candidate(ZoneId ZoneId, bool CoversPoint, Geometry Clipped, Geometry Circle);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No geofencing zones are imported; every ride is allowed everywhere")]
    private static partial void LogNotConfigured(ILogger logger);
}
