using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;

namespace ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Pong;

// A minimal "receiver" module with its own schema. It counts how many times it applied each PingSent,
// which is exactly what the Inbox must keep at 1.

internal sealed class ReceivedPing
{
    public ReceivedPing(Guid pingId, string message)
    {
        PingId = pingId;
        Message = message;
        TimesApplied = 1;
    }

    public Guid PingId { get; private init; }

    public string Message { get; private init; }

    public int TimesApplied { get; private set; }

    public void ApplyAgain() => TimesApplied++;
}

internal sealed class PongDbContext(DbContextOptions<PongDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "pong";

    public DbSet<ReceivedPing> ReceivedPings => Set<ReceivedPing>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new ReceivedPingConfiguration());
    }

    private sealed class ReceivedPingConfiguration : IEntityTypeConfiguration<ReceivedPing>
    {
        public void Configure(EntityTypeBuilder<ReceivedPing> builder)
        {
            builder.ToTable("received_pings");
            builder.HasKey(p => p.PingId);
            builder.Property(p => p.PingId).ValueGeneratedNever();
            builder.Property(p => p.Message).IsRequired();
        }
    }
}

/// <summary>Test hook: makes the consumer throw for the first N deliveries of a given message text.</summary>
internal sealed class FailureInjector
{
    private int _remainingFailures;

    public string? FailMessage { get; private set; }

    public void FailNext(string message, int times)
    {
        FailMessage = message;
        _remainingFailures = times;
    }

    public bool ShouldFail(string message) =>
        message == FailMessage && Interlocked.Decrement(ref _remainingFailures) >= 0;
}
