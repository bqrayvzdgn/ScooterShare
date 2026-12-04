using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure;

/// <remarks>
/// Registration (1.2) and the state machine (1.3) columns. The location step (1.4) adds the rest of
/// ARCHITECTURE.md §10's <c>vehicles</c> columns with a forward-only migration.
/// </remarks>
internal sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public const string CodeIndexName = "ux_vehicles_code";

    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("vehicles");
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
