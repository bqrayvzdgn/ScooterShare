using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.Telemetry.Devices;

namespace ScooterShare.Telemetry.Infrastructure;

internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public const string MqttUsernameIndexName = "ux_devices_mqtt_username";

    public void Configure(EntityTypeBuilder<Device> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("devices");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("vehicle_id").ValueGeneratedNever();
        builder.Ignore(d => d.VehicleId);

        builder.Property(d => d.MqttUsername).HasMaxLength(Device.MaxUsernameLength).IsRequired();
        builder.HasIndex(d => d.MqttUsername).IsUnique().HasDatabaseName(MqttUsernameIndexName);

        builder.Property(d => d.RegisteredAt).IsRequired();
        builder.Property(d => d.ProvisionedAt).IsRequired();

        builder.Property(d => d.LastEpoch);
        builder.Property(d => d.LastSeq);
        builder.Property(d => d.LastReportedLat);
        builder.Property(d => d.LastReportedLon);
        builder.Property(d => d.LastReportedAt);
        builder.Property(d => d.LastReportedLocked);

        // xmin: PostgreSQL's hidden row version. With several Telemetry replicas two batches may update the same
        // device; EF then refuses the second UPDATE instead of silently losing the first.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(d => d.DomainEvents);
    }
}
