using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Telemetry.Commands;
using ScooterShare.Telemetry.Devices;

namespace ScooterShare.Telemetry.Infrastructure;

/// <summary>
/// Lives in its own <c>telemetry</c> database (ARCHITECTURE.md §3), not just its own schema: the service can never
/// read the monolith's tables. It reuses the module conventions anyway (schema, snake_case, Outbox/Inbox tables).
/// </summary>
internal sealed class TelemetryDbContext(DbContextOptions<TelemetryDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "telemetry";

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<DeviceCommand> DeviceCommands => Set<DeviceCommand>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new DeviceConfiguration());
        modelBuilder.ApplyConfiguration(new DeviceCommandConfiguration());
    }
}
