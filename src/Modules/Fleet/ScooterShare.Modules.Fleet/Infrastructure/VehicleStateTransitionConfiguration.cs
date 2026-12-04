using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure;

internal sealed class VehicleStateTransitionConfiguration : IEntityTypeConfiguration<VehicleStateTransition>
{
    public void Configure(EntityTypeBuilder<VehicleStateTransition> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("vehicle_state_history");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.FromState).HasConversion<SnakeCaseEnumConverter<VehicleState>>().IsRequired();
        builder.Property(t => t.ToState).HasConversion<SnakeCaseEnumConverter<VehicleState>>().IsRequired();
        builder.Property(t => t.EventType).HasConversion<SnakeCaseEnumConverter<VehicleEventType>>().IsRequired();
        builder.Property(t => t.Source).HasMaxLength(VehicleStateTransition.MaxSourceLength).IsRequired();

        // "What happened to this vehicle, in order" is the only question asked of this table.
        builder.HasIndex(t => new { t.VehicleId, t.OccurredAt });
    }
}
