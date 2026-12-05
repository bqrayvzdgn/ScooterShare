using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;
using ScooterShare.Modules.Fleet.Infrastructure;

namespace ScooterShare.Modules.Fleet.Seeding;

/// <summary>
/// Fills an empty development database with one vehicle type and <see cref="FleetSeedOptions.VehicleCount"/>
/// vehicles (<c>KDK-0001</c>, <c>KDK-0002</c> ...). Vehicles are created through <see cref="Vehicle.Register"/>,
/// exactly like a real registration, so each one publishes <see cref="VehicleRegistered"/> through the Outbox.
/// </summary>
/// <remarks>
/// Safe to run again and from several instances at once: only missing codes are added, and when two instances
/// race for the same code the unique index lets one INSERT win while the other skips that vehicle.
/// </remarks>
internal sealed partial class FleetSeeder(
    FleetDbContext db,
    IOptions<FleetSeedOptions> options,
    TimeProvider timeProvider,
    ILogger<FleetSeeder> logger)
{
    public const string VehicleTypeCode = "scooter_standing";

    /// <summary>Recorded as the source of the seed's state transitions in <c>vehicle_state_history</c>.</summary>
    public const string SeedSource = "seed";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var vehicleTypeId = await EnsureVehicleTypeAsync(settings, cancellationToken);

        var wantedCodes = Enumerable.Range(1, settings.VehicleCount)
            .Select(number => string.Create(CultureInfo.InvariantCulture, $"{settings.VehicleCodePrefix}-{number:D4}"))
            .ToList();
        var existingCodes = await db.Vehicles.AsNoTracking()
            .Where(v => wantedCodes.Contains(v.Code))
            .Select(v => v.Code)
            .ToListAsync(cancellationToken);

        var added = 0;
        foreach (var code in wantedCodes.Except(existingCodes))
        {
            var vehicle = Expect(Vehicle.Register(code, vehicleTypeId, timeProvider.GetUtcNow()));
            if (await TryInsertAsync(vehicle, cancellationToken))
            {
                added++;
            }
        }

        FleetTelemetry.VehiclesRegistered.Add(added);
        LogSeeded(logger, added, settings.VehicleCount);

        if (settings.PlaceVehicles)
        {
            await PlaceUnplacedVehiclesAsync(settings, wantedCodes, cancellationToken);
        }
    }

    /// <summary>
    /// Gives every seeded vehicle that has never reported a position one inside the configured area. Also covers
    /// a database seeded before step 1.4, whose vehicles have no location yet.
    /// </summary>
    private async Task PlaceUnplacedVehiclesAsync(FleetSeedOptions settings, List<string> wantedCodes, CancellationToken cancellationToken)
    {
        var unplaced = await db.Vehicles
            .Where(v => wantedCodes.Contains(v.Code) && v.LastLocation == null)
            .ToListAsync(cancellationToken);
        if (unplaced.Count == 0)
        {
            return;
        }

        var center = new GeoPoint(settings.CenterLat, settings.CenterLon);
        foreach (var vehicle in unplaced)
        {
            var number = wantedCodes.IndexOf(vehicle.Code) + 1;
            var location = SeedLayout.Spread(center, settings.SpreadM, number, wantedCodes.Count);
            Expect(vehicle.ReportLocation(location, SeedLayout.Battery(number), timeProvider.GetUtcNow(), SeedSource));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            LogPlaced(logger, unplaced.Count);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another instance placed them first (xmin changed under us); its positions are just as good.
            db.ChangeTracker.Clear();
        }
    }

    private async Task<VehicleTypeId> EnsureVehicleTypeAsync(FleetSeedOptions settings, CancellationToken cancellationToken)
    {
        var existing = await FindVehicleTypeIdAsync(cancellationToken);
        if (existing is { } id)
        {
            return id;
        }

        var vehicleType = Expect(VehicleType.Create(VehicleTypeCode, VehicleFormFactor.ScooterStanding, VehiclePropulsion.Electric, settings.MaxRangeM));
        if (await TryInsertAsync(vehicleType, cancellationToken))
        {
            return vehicleType.Id;
        }

        // Another instance inserted it a moment ago; use theirs.
        return await FindVehicleTypeIdAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Vehicle type '{VehicleTypeCode}' vanished right after a unique violation.");
    }

    private async Task<VehicleTypeId?> FindVehicleTypeIdAsync(CancellationToken cancellationToken)
    {
        var ids = await db.VehicleTypes.AsNoTracking()
            .Where(t => t.Code == VehicleTypeCode)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
        return ids.Count == 0 ? null : ids[0];
    }

    /// <summary>
    /// One row per <c>SaveChanges</c>, so losing a race costs only that row. On a unique violation the failed
    /// entity (and its Outbox message) is dropped from the change tracker; nothing was committed for it.
    /// </summary>
    private async Task<bool> TryInsertAsync(object entity, CancellationToken cancellationToken)
    {
        db.Add(entity);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>The options are validated at startup, so a domain rejection here means a programming error.</summary>
    private static T Expect<T>(Result<T> result) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"Seed data was rejected by the domain: {result.Error.Code}.");

    private static void Expect(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"Seed data was rejected by the domain: {result.Error.Code}.");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Fleet seed added {Added} of {Wanted} vehicles")]
    private static partial void LogSeeded(ILogger logger, int added, int wanted);

    [LoggerMessage(Level = LogLevel.Information, Message = "Fleet seed placed {Count} vehicles on the map")]
    private static partial void LogPlaced(ILogger logger, int count);
}
