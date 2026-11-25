using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;

namespace ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Ping;

// A minimal "sender" module used only to exercise the Outbox end to end: the Ping aggregate raises a
// domain event, the mapper turns it into the public PingSent integration event.

/// <summary>The trial integration event (would live in a module's .Contracts project).</summary>
public sealed record PingSent : IntegrationEvent
{
    public required Guid PingId { get; init; }

    public required string Message { get; init; }
}

internal readonly record struct PingId(Guid Value) : IStronglyTypedId<PingId>
{
    public static PingId From(Guid value) => new(value);

    public static PingId New() => new(Guid.CreateVersion7());
}

internal sealed record PingCreated(PingId PingId, string Message, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed class PingMessage : AggregateRoot<PingId>
{
    private PingMessage(PingId id, string message)
        : base(id)
    {
        Message = message;
    }

    public string Message { get; private set; }

    public static PingMessage Create(string message, DateTimeOffset now)
    {
        var ping = new PingMessage(PingId.New(), message);
        ping.Raise(new PingCreated(ping.Id, message, now));
        return ping;
    }
}

internal sealed class PingCreatedMapper : DomainEventMapper<PingCreated>
{
    protected override IIntegrationEvent Map(PingCreated domainEvent) => new PingSent
    {
        PingId = domainEvent.PingId.Value,
        Message = domainEvent.Message,
        OccurredAt = domainEvent.OccurredAt,
    };
}

internal sealed class PingDbContext(DbContextOptions<PingDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "ping";

    public DbSet<PingMessage> Pings => Set<PingMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new PingMessageConfiguration());
    }

    private sealed class PingMessageConfiguration : IEntityTypeConfiguration<PingMessage>
    {
        public void Configure(EntityTypeBuilder<PingMessage> builder)
        {
            builder.ToTable("pings");
            builder.HasKey(p => p.Id);
            builder.Property(p => p.Message).IsRequired();
            builder.Ignore(p => p.DomainEvents);
        }
    }
}
