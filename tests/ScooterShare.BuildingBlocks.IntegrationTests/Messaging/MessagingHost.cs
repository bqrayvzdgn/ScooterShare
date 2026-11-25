using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Ping;
using ScooterShare.BuildingBlocks.IntegrationTests.Messaging.Modules.Pong;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.BuildingBlocks.IntegrationTests.Messaging;

/// <summary>
/// A real host wired exactly like the API will be: two modules (Ping, Pong), each with its own schema,
/// Outbox processor and Inbox, talking through the RabbitMQ container.
/// </summary>
internal static class MessagingHost
{
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);
    private static bool _schemaCreated;

    public static IHost Build(InfrastructureFixture infrastructure)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:RabbitMq"] = infrastructure.RabbitMqConnectionString,
            ["Messaging:Outbox:PollingInterval"] = "00:00:00.100",
            ["Messaging:Outbox:BatchSize"] = "50",
            ["Messaging:Outbox:MaxAttempts"] = "5",
            ["Messaging:ConsumerRetry:RetryLimit"] = "3",
            ["Messaging:ConsumerRetry:InitialInterval"] = "00:00:00.100",
            ["Messaging:ConsumerRetry:IntervalIncrement"] = "00:00:00.100",
        });

        builder.AddScooterShareMessaging(typeof(MessagingHost).Assembly);
        builder.Services.AddModuleDbContext<PingDbContext>(infrastructure.PostgresConnectionString);
        builder.Services.AddModuleDbContext<PongDbContext>(infrastructure.PostgresConnectionString);
        builder.Services.AddDomainEventMapper<PingCreatedMapper>();
        builder.Services.AddSingleton<FailureInjector>();
        builder.Services.AddSingleton<ConsumedCounter>();
        builder.Services.AddConsumeObserver<ConsumedCounter>(sp => sp.GetRequiredService<ConsumedCounter>());

        return builder.Build();
    }

    /// <summary>
    /// Creates the module schemas once per test run. Real modules will use migrations; here the EF model is
    /// enough. <c>CreateTables</c> is used instead of <c>EnsureCreated</c> because the latter skips a
    /// database that already has any table (the second module would get nothing).
    /// </summary>
    public static async Task EnsureSchemaAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await SchemaLock.WaitAsync(cancellationToken);
        try
        {
            if (_schemaCreated)
            {
                return;
            }

            await using var scope = services.CreateAsyncScope();
            foreach (var context in new DbContext[]
                     {
                         scope.ServiceProvider.GetRequiredService<PingDbContext>(),
                         scope.ServiceProvider.GetRequiredService<PongDbContext>(),
                     })
            {
                await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(cancellationToken);
            }

            _schemaCreated = true;
        }
        finally
        {
            SchemaLock.Release();
        }
    }
}

/// <summary>Counts finished consume attempts per message type, so a test knows when a redelivery was handled.</summary>
internal sealed class ConsumedCounter : IConsumeObserver
{
    private int _pingSentConsumed;

    public int PingSentConsumed => Volatile.Read(ref _pingSentConsumed);

    public Task PreConsume<T>(ConsumeContext<T> context)
        where T : class => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context)
        where T : class
    {
        if (context.Message is PingSent)
        {
            Interlocked.Increment(ref _pingSentConsumed);
        }

        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception)
        where T : class => Task.CompletedTask;
}
