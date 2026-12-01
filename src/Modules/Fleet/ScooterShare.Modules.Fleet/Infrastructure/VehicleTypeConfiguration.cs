using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Fleet.Domain;

namespace ScooterShare.Modules.Fleet.Infrastructure;

internal sealed class VehicleTypeConfiguration : IEntityTypeConfiguration<VehicleType>
{
    public const string CodeIndexName = "ux_vehicle_types_code";

    public void Configure(EntityTypeBuilder<VehicleType> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("vehicle_types");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Code).HasMaxLength(VehicleType.MaxCodeLength).IsRequired();
        builder.HasIndex(t => t.Code).IsUnique().HasDatabaseName(CodeIndexName);

        builder.Property(t => t.FormFactor).HasConversion<SnakeCaseEnumConverter<VehicleFormFactor>>().IsRequired();
        builder.Property(t => t.Propulsion).HasConversion<SnakeCaseEnumConverter<VehiclePropulsion>>().IsRequired();

        builder.Ignore(t => t.DomainEvents);
    }
}
