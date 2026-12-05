using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure;

internal sealed class FleetDbContext(DbContextOptions<FleetDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "fleet";

    public DbSet<VehicleType> VehicleTypes => Set<VehicleType>();

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // PostGIS adds geometry types and spatial functions to PostgreSQL. The migration runs
        // "CREATE EXTENSION IF NOT EXISTS postgis", so a fresh database (e.g. a test container) gets it too.
        modelBuilder.HasPostgresExtension("postgis");

        modelBuilder.ApplyConfiguration(new VehicleTypeConfiguration());
        modelBuilder.ApplyConfiguration(new VehicleConfiguration());
        modelBuilder.ApplyConfiguration(new VehicleStateTransitionConfiguration());
    }
}
