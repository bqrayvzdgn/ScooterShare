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
        builder.HasKey(d => d.VehicleId);
        builder.Property(d => d.VehicleId).ValueGeneratedNever();

        builder.Property(d => d.MqttUsername).HasMaxLength(Device.MaxUsernameLength).IsRequired();
        builder.HasIndex(d => d.MqttUsername).IsUnique().HasDatabaseName(MqttUsernameIndexName);

        builder.Property(d => d.RegisteredAt).IsRequired();
        builder.Property(d => d.ProvisionedAt).IsRequired();
    }
}
