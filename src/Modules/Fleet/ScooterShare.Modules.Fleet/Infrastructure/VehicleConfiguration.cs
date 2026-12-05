using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure;

/// <remarks>
/// Registration (1.2), state machine (1.3) and location (1.4) columns. <c>current_rental_id</c> from
/// ARCHITECTURE.md §10 arrives with Rentals (4.2).
/// </remarks>
internal sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public const string CodeIndexName = "ux_vehicles_code";

    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // The domain already refuses other values; the database is the last line of defence.
        builder.ToTable("vehicles", t => t.HasCheckConstraint("ck_vehicles_battery_pct", "battery_pct BETWEEN 0 AND 100"));
        builder.HasKey(v => v.Id);

        builder.Property(v => v.Code).HasMaxLength(Vehicle.MaxCodeLength).IsRequired();
        builder.HasIndex(v => v.Code).IsUnique().HasDatabaseName(CodeIndexName);

        // Both tables live in the module's own schema, so a real foreign key is allowed here (CLAUDE.md forbids
        // them only across schemas).
        builder.HasOne<VehicleType>().WithMany().HasForeignKey(v => v.VehicleTypeId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(v => v.State)
            .HasColumnName("vehicle_state")
            .HasConversion<SnakeCaseEnumConverter<VehicleState>>()
            .IsRequired();

        builder.Property(v => v.LastEventType).HasConversion<SnakeCaseEnumConverter<VehicleEventType>>();
        builder.Property(v => v.StateBeforeCommsLost).HasConversion<SnakeCaseEnumConverter<VehicleState>>();
        builder.Property(v => v.IsContactable);
        builder.Property(v => v.LastSeenAt);

        builder.Property(v => v.LastLocation)
            .HasConversion<GeoPointToPointConverter>()
            .HasColumnType(GeoPointToPointConverter.ColumnType);
        builder.Property(v => v.BatteryPct);

        // The history is part of the aggregate so a transition and its history row are saved together, but it is
        // never loaded: the vehicle only appends to it. A same-schema foreign key keeps orphan rows impossible.
        builder.HasMany(v => v.StateHistory)
            .WithOne()
            .HasForeignKey(t => t.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.StateHistory).UsePropertyAccessMode(PropertyAccessMode.Field);

        // xmin: PostgreSQL's hidden row version. The state machine (1.3) updates vehicles from several consumers,
        // and this makes a lost update impossible: EF adds "WHERE xmin = <value I read>" to every UPDATE.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(v => v.DomainEvents);
    }
}
