using Microsoft.EntityFrameworkCore;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure.Geo;

/// <summary>
/// Copies what PostgreSQL says about vehicles into <see cref="FleetGeoIndex"/>. It always reads the current row and
/// never trusts an event's payload, so events that arrive twice or out of order still leave Redis matching the
/// database.
/// </summary>
internal sealed class VehicleGeoProjection(FleetDbContext db, FleetGeoIndex index)
{
    /// <summary>On the map if the vehicle is available and has a location, off the map otherwise.</summary>
    public async Task ProjectAsync(VehicleId vehicleId, CancellationToken cancellationToken)
    {
        var row = await db.Vehicles.AsNoTracking()
            .Where(v => v.Id == vehicleId)
            .Select(v => new { v.Id, v.VehicleTypeId, v.Code, v.State, v.BatteryPct, v.LastLocation })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return;
        }

        if (row is { State: VehicleState.Available, LastLocation: { } location })
        {
            await index.AddAsync(new VehicleGeoEntry(row.Id, row.VehicleTypeId, row.Code, row.BatteryPct, location), cancellationToken);
        }
        else
        {
            await index.RemoveAsync(row.Id, row.VehicleTypeId, cancellationToken);
        }
    }

    /// <summary>Rebuilds the whole index from the database.</summary>
    public async Task<int> RebuildAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Vehicles.AsNoTracking()
            .Where(v => v.State == VehicleState.Available && v.LastLocation != null)
            .Select(v => new { v.Id, v.VehicleTypeId, v.Code, v.BatteryPct, v.LastLocation })
            .ToListAsync(cancellationToken);

        var entries = rows.Select(r => new VehicleGeoEntry(r.Id, r.VehicleTypeId, r.Code, r.BatteryPct, r.LastLocation!.Value)).ToList();
        await index.RebuildAsync(entries, cancellationToken);
        return entries.Count;
    }
}
