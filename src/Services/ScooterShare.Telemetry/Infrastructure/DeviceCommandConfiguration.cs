using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Telemetry.Commands;

namespace ScooterShare.Telemetry.Infrastructure;

internal sealed class DeviceCommandConfiguration : IEntityTypeConfiguration<DeviceCommand>
{
    public const int MaxTypeLength = 32;
    public const int MaxResultLength = 16;
    public const int MaxReasonLength = 64;

    /// <summary>W3C traceparent is 55 characters; room for a future version.</summary>
    public const int MaxTraceParentLength = 128;

    public void Configure(EntityTypeBuilder<DeviceCommand> builder)
    {
        builder.ToTable("device_commands");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("command_id").ValueGeneratedNever();
        builder.Ignore(c => c.CommandId);
        builder.Ignore(c => c.IsOpen);

        builder.Property(c => c.Type).HasMaxLength(MaxTypeLength);
        builder.Property(c => c.Status).HasConversion<SnakeCaseEnumConverter<DeviceCommandStatus>>().HasMaxLength(MaxResultLength);
        builder.Property(c => c.Result).HasMaxLength(MaxResultLength);
        builder.Property(c => c.Reason).HasMaxLength(MaxReasonLength);
        builder.Property(c => c.TraceParent).HasMaxLength(MaxTraceParentLength);

        // The dispatcher's query: open commands whose next look is due. A partial index stays small, because
        // finished commands (nearly all of them) are not in it.
        builder.HasIndex(c => c.NextAttemptAt)
            .HasDatabaseName("ix_device_commands_open_next_attempt_at")
            .HasFilter("status IN ('pending', 'sent')");
        builder.HasIndex(c => c.VehicleId);

        // Optimistic concurrency on PostgreSQL's row version; the dispatcher and the ack handler also lock the row.
        builder.Property<uint>("xmin").IsRowVersion();
        builder.Ignore(c => c.DomainEvents);
    }
}
