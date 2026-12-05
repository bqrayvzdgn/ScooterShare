using System.Reflection;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.BuildingBlocks.Infrastructure.Observability;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;

namespace ScooterShare.BuildingBlocks.Infrastructure.Messaging;

public static class MessagingExtensions
{
    public const string RabbitMqConnectionStringName = "RabbitMq";

    /// <summary>
    /// Registers MassTransit on RabbitMQ (called once per host) with the consumers found in
    /// <paramref name="consumerAssemblies"/> (each module passes its own assembly).
    /// </summary>
    public static IHostApplicationBuilder AddScooterShareMessaging(this IHostApplicationBuilder builder, params Assembly[] consumerAssemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var rabbitMq = builder.Configuration.GetConnectionString(RabbitMqConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{RabbitMqConnectionStringName}' is missing.");

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddOptions<OutboxOptions>()
            .BindConfiguration(OutboxOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddOptions<ConsumerRetryOptions>()
            .BindConfiguration(ConsumerRetryOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        builder.Services.AddMassTransit(bus =>
        {
            bus.SetEndpointNameFormatter(new ModuleEndpointNameFormatter());
            bus.AddConsumers(FindConsumerTypes(consumerAssemblies));

            bus.AddConfigureEndpointsCallback((context, _, endpoint) =>
            {
                // A few retries with growing delays, then MassTransit moves the message to <queue>_error.
                var retry = context.GetRequiredService<IOptions<ConsumerRetryOptions>>().Value;
                endpoint.UseMessageRetry(r => r.Incremental(retry.RetryLimit, retry.InitialInterval, retry.IntervalIncrement));
            });

            bus.UsingRabbitMq((context, rabbit) =>
            {
                rabbit.Host(new Uri(rabbitMq));

                // Only concrete events get an exchange; the shared base types would just add noise.
                rabbit.Publish<IIntegrationEvent>(p => p.Exclude = true);
                rabbit.Publish<IntegrationEvent>(p => p.Exclude = true);

                rabbit.ConfigureEndpoints(context);
            });
        });

        // MassTransit emits its own spans (publish, receive, consume) under this source name.
        builder.Services.ConfigureScooterShareTracing(tracing => tracing.AddSource("MassTransit"));
        return builder;
    }

    /// <summary>
    /// Module consumers are <c>internal</c> (CLAUDE.md), and MassTransit's assembly scan only picks up
    /// public types, so the consumers are found here and registered explicitly.
    /// </summary>
    private static Type[] FindConsumerTypes(Assembly[] assemblies) =>
        assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }
                && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IConsumer<>)))
            .ToArray();

    /// <summary>
    /// Registers a module's <see cref="ModuleDbContext"/> together with its Outbox: the SaveChanges
    /// interceptor that fills it and the background processor that drains it.
    /// </summary>
    /// <param name="configureNpgsql">Provider plugins a module needs, e.g. <c>o =&gt; o.UseNetTopologySuite()</c> for PostGIS.</param>
    public static IServiceCollection AddModuleDbContext<TContext>(
        this IServiceCollection services,
        string connectionString,
        Action<NpgsqlDbContextOptionsBuilder>? configureNpgsql = null)
        where TContext : ModuleDbContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<DomainEventsToOutboxInterceptor>();
        services.AddDbContext<TContext>((sp, options) => options
            .UseNpgsql(connectionString, npgsql => configureNpgsql?.Invoke(npgsql))
            .AddInterceptors(sp.GetRequiredService<DomainEventsToOutboxInterceptor>()));

        services.AddScoped<OutboxPublisher<TContext>>();
        services.AddHostedService<OutboxProcessor<TContext>>();
        return services;
    }

    /// <summary>Registers a mapper that turns one of the module's domain events into an integration event.</summary>
    public static IServiceCollection AddDomainEventMapper<TMapper>(this IServiceCollection services)
        where TMapper : class, IDomainEventMapper
    {
        services.AddSingleton<IDomainEventMapper, TMapper>();
        return services;
    }
}
