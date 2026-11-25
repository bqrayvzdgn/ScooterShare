using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ScooterShare.BuildingBlocks.Infrastructure.Api;

public static class ApiDefaultsExtensions
{
    /// <summary>JSON: camelCase properties, snake_case enum strings (MDS/GBFS style).</summary>
    public static void ConfigureScooterShareJson(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
    }

    public static IServiceCollection AddScooterShareApiDefaults(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(o => ConfigureScooterShareJson(o.SerializerOptions));
        // RFC 9457 problem details for every error response, including unhandled exceptions.
        services.AddProblemDetails();
        services.AddOpenApi();
        services.AddHealthChecks();
        return services;
    }

    /// <summary>
    /// <c>/health</c> runs every registered check (database, Redis, broker...);
    /// <c>/health/live</c> only says the process is up.
    /// </summary>
    public static IEndpointRouteBuilder MapScooterShareHealthChecks(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = WriteHealthReportAsync });
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        return app;
    }

    private static Task WriteHealthReportAsync(HttpContext context, HealthReport report)
    {
        var body = new
        {
            status = report.Status.ToString(),
            totalDurationMs = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.ToDictionary(
                e => e.Key,
                e => new { status = e.Value.Status.ToString(), description = e.Value.Description, error = e.Value.Exception?.Message }),
        };
        return context.Response.WriteAsJsonAsync(body, context.RequestAborted);
    }
}
