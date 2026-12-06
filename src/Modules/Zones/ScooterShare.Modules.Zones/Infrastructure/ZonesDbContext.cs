using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Zones.Domain;
using ScooterShare.Modules.Zones.Import;

namespace ScooterShare.Modules.Zones.Infrastructure;

internal sealed class ZonesDbContext(DbContextOptions<ZonesDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "zones";

    public DbSet<Zone> Zones => Set<Zone>();

    public DbSet<GlobalRule> GlobalRules => Set<GlobalRule>();

    public DbSet<ZoneImport> ZoneImports => Set<ZoneImport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // "CREATE EXTENSION IF NOT EXISTS postgis": Fleet asks for it too; whichever migration runs first creates it.
        modelBuilder.HasPostgresExtension("postgis");

        modelBuilder.ApplyConfiguration(new ZoneConfiguration());
        modelBuilder.ApplyConfiguration(new GlobalRuleConfiguration());
        modelBuilder.ApplyConfiguration(new ZoneImportConfiguration());
    }
}
