using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Ping;
using ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Pong;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.BuildingBlocks.IntegrationTests.Messaging;

/// <summary>
/// Step 0.5 "done" criterion: with real PostgreSQL and RabbitMQ, an event is never lost (Outbox) and
/// never processed twice (Inbox).
/// </summary>
[Collection(InfrastructureTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class OutboxInboxTests(InfrastructureFixture infrastructure) : IAsyncLifetime
{
    private readonly IHost _host = MessagingHost.Build(infrastructure);
    private readonly DatabaseReset _reset = new(infrastructure.PostgresConnectionString, "ping", "pong");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await MessagingHost.EnsureSchemaAsync(_host.Services, Ct);
        await _reset.ResetAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        _host.Dispose();
    }

    [Fact]
    public async Task SaveChanges_WhenAggregateRaisesEvent_EventIsConsumedExactlyOnce()
    {
        // Arrange
        await _host.StartAsync(Ct);

        // Act
        var pingId = await SavePingAsync("hello");

        // Assert
        var received = await WaitForReceivedPingAsync(pingId);
        received.Message.ShouldBe("hello");
        received.TimesApplied.ShouldBe(1);
        await Eventually.UntilAsync(
            _ => QueryAsync<PingDbContext, bool>(db => db.Set<OutboxMessage>().AllAsync(m => m.ProcessedAt != null, Ct)),
            processed => processed,
            Ct,
            because: "the outbox row should be marked processed");
    }

    [Fact]
    public async Task SaveChanges_WhenTransactionRollsBack_NoOutboxMessageIsStored()
    {
        // Arrange
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PingDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);
        db.Pings.Add(PingMessage.Create("never committed", DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(Ct);

        // Act
        await transaction.RollbackAsync(Ct);

        // Assert: the event disappears together with the business data, so no phantom event is published.
        var outboxCount = await QueryAsync<PingDbContext, int>(d => d.Set<OutboxMessage>().CountAsync(Ct));
        outboxCount.ShouldBe(0);
    }

    [Fact]
    public async Task OutboxProcessor_WhenAppStopsBeforePublishing_PublishesAfterRestart()
    {
        // Arrange: the host is not running yet, so nothing publishes. This is the state right after a crash
        // between "commit" and "publish to RabbitMQ".
        var pingId = await SavePingAsync("survives a crash");
        var pending = await QueryAsync<PingDbContext, int>(db => db.Set<OutboxMessage>().CountAsync(m => m.ProcessedAt == null, Ct));
        pending.ShouldBe(1);

        // Act: the application comes back.
        await _host.StartAsync(Ct);

        // Assert
        var received = await WaitForReceivedPingAsync(pingId);
        received.TimesApplied.ShouldBe(1);
    }

    [Fact]
    public async Task Consume_WhenSameEventDeliveredTwice_HandlerAppliesItOnce()
    {
        // Arrange: the same event (same EventId) published twice simulates an at-least-once redelivery.
        // Publishing directly from a test is fine; production code publishes only through the Outbox.
        await _host.StartAsync(Ct);
        var bus = _host.Services.GetRequiredService<IBus>();
        var counter = _host.Services.GetRequiredService<ConsumedCounter>();
        var duplicate = new PingSent { PingId = Guid.CreateVersion7(), Message = "twice", OccurredAt = DateTimeOffset.UtcNow };

        // Act
        await bus.Publish(duplicate, Ct);
        await bus.Publish(duplicate, Ct);
        await Eventually.UntilAsync(_ => Task.FromResult(counter.PingSentConsumed), count => count >= 2, Ct, because: "both copies should be consumed");

        // Assert
        var received = await WaitForReceivedPingAsync(duplicate.PingId);
        received.TimesApplied.ShouldBe(1);
        var inboxRows = await QueryAsync<PongDbContext, int>(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == duplicate.EventId, Ct));
        inboxRows.ShouldBe(1);
    }

    [Fact]
    public async Task Consume_WhenHandlerFailsOnce_MessageIsRetriedAndAppliedOnce()
    {
        // Arrange: the first attempt throws after the Inbox row was written. The rollback must remove the
        // Inbox row too, otherwise the retry would be wrongly skipped as a duplicate and the event lost.
        _host.Services.GetRequiredService<FailureInjector>().FailNext("flaky", times: 1);
        await _host.StartAsync(Ct);

        // Act
        var pingId = await SavePingAsync("flaky");

        // Assert
        var received = await WaitForReceivedPingAsync(pingId);
        received.TimesApplied.ShouldBe(1);
    }

    private async Task<Guid> SavePingAsync(string message)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PingDbContext>();
        var ping = PingMessage.Create(message, DateTimeOffset.UtcNow);
        db.Pings.Add(ping);
        await db.SaveChangesAsync(Ct);
        return ping.Id.Value;
    }

    private Task<ReceivedPing> WaitForReceivedPingAsync(Guid pingId) =>
        Eventually.UntilAsync(
            _ => QueryAsync<PongDbContext, ReceivedPing?>(db => db.ReceivedPings.AsNoTracking().SingleOrDefaultAsync(p => p.PingId == pingId, Ct)),
            received => received is not null,
            Ct,
            because: $"ping {pingId} should reach the Pong module")!;

    private async Task<T> QueryAsync<TContext, T>(Func<TContext, Task<T>> query)
        where TContext : DbContext
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TContext>());
    }
}
