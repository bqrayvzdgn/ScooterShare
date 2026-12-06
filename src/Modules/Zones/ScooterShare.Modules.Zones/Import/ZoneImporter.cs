using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Zones.Domain;
using ScooterShare.Modules.Zones.Infrastructure;

namespace ScooterShare.Modules.Zones.Import;

/// <summary>What an import did.</summary>
internal enum ZoneImportOutcome
{
    /// <summary>The zones in the database were replaced by the file's.</summary>
    Imported,

    /// <summary>The file is the one already loaded; nothing changed.</summary>
    Unchanged,
}

/// <summary>
/// Loads a GBFS <c>geofencing_zones.json</c> into the <c>zones</c> schema (K26).
/// </summary>
/// <remarks>
/// A GBFS feed is always the complete list, so an import replaces every zone and global rule in one transaction:
/// readers see either the old set or the new one, never a mix. The file is checked completely before anything is
/// deleted, so a bad file leaves the current zones in place. The same file (same SHA-256) is skipped.
/// </remarks>
internal sealed partial class ZoneImporter(ZonesDbContext db, TimeProvider timeProvider, ILogger<ZoneImporter> logger)
{
    public async Task<Result<ZoneImportOutcome>> ImportAsync(byte[] file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);

        var hash = Convert.ToHexStringLower(SHA256.HashData(file));
        var current = await db.ZoneImports.AsNoTracking()
            .OrderByDescending(i => i.ImportedAt)
            .Select(i => i.Sha256)
            .FirstOrDefaultAsync(cancellationToken);
        if (current == hash)
        {
            ZonesTelemetry.Imports.Add(1, new KeyValuePair<string, object?>("outcome", "unchanged"));
            return ZoneImportOutcome.Unchanged;
        }

        var feed = GbfsGeofencingParser.Parse(file);
        if (feed.IsFailure)
        {
            ZonesTelemetry.Imports.Add(1, new KeyValuePair<string, object?>("outcome", "invalid"));
            LogRejected(logger, feed.Error!.Message);
            return feed.Error!;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Rules go with their zone (ON DELETE CASCADE).
        await db.Zones.ExecuteDeleteAsync(cancellationToken);
        await db.GlobalRules.ExecuteDeleteAsync(cancellationToken);

        foreach (var parsed in feed.Value.Zones)
        {
            db.Zones.Add(parsed.Zone);
            db.Entry(parsed.Zone).Property(ZoneConfiguration.AreaProperty).CurrentValue = parsed.Area;
        }

        db.GlobalRules.AddRange(feed.Value.GlobalRules.Select((rule, position) => new GlobalRule(position, rule)));
        db.ZoneImports.Add(new ZoneImport(hash, timeProvider.GetUtcNow(), feed.Value.Zones.Count));

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        ZonesTelemetry.Imports.Add(1, new KeyValuePair<string, object?>("outcome", "imported"));
        LogImported(logger, feed.Value.Zones.Count, feed.Value.GlobalRules.Count, hash);
        return ZoneImportOutcome.Imported;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Imported {ZoneCount} zones and {GlobalRuleCount} global rules (file {Sha256})")]
    private static partial void LogImported(ILogger logger, int zoneCount, int globalRuleCount, string sha256);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected a geofencing_zones.json: {Reason}")]
    private static partial void LogRejected(ILogger logger, string reason);
}
