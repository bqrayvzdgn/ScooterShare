using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ScooterShare.BuildingBlocks.Infrastructure.Observability;

/// <summary>
/// OpenTelemetry setup shared by every host (API, Telemetry service).
/// </summary>
/// <remarks>
/// OpenTelemetry in one paragraph: the app is instrumented once with the standard .NET APIs
/// (<see cref="System.Diagnostics.ActivitySource"/> for traces, <see cref="System.Diagnostics.Metrics.Meter"/>
/// for metrics, <see cref="ILogger"/> for logs). The OpenTelemetry SDK collects whatever is produced by the
/// sources/meters registered below and ships it over the OTLP protocol to a backend. In development that
/// backend is the Aspire Dashboard (http://localhost:18888); in production it could be Grafana/Tempo without
/// any code change. The OTLP endpoint comes from the standard <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> setting.
/// </remarks>
public static class ObservabilityExtensions
{
    public static IHostApplicationBuilder AddScooterShareObservability(
        this IHostApplicationBuilder builder,
        string serviceName,
        IEnumerable<string> activitySourceAndMeterNames)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var names = activitySourceAndMeterNames.ToArray();

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddSource(names)
                .AddAspNetCoreInstrumentation(options =>
                    // Health probes would flood the trace list with noise.
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                .AddHttpClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddMeter(names)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        // UseOtlpExporter reads OTEL_EXPORTER_OTLP_ENDPOINT / OTEL_EXPORTER_OTLP_PROTOCOL from configuration.
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    /// <summary>Lets a module plug its own tracing sources (e.g. Npgsql, MassTransit) into the shared pipeline.</summary>
    public static IServiceCollection ConfigureScooterShareTracing(this IServiceCollection services, Action<TracerProviderBuilder> configure)
    {
        services.ConfigureOpenTelemetryTracerProvider(configure);
        return services;
    }
}
