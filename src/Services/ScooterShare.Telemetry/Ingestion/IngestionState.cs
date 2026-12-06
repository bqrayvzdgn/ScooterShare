using Microsoft.Extensions.Diagnostics.HealthChecks;
using ScooterShare.Telemetry.Mqtt;

namespace ScooterShare.Telemetry.Ingestion;

/// <summary>Whether the ingestion subscription is live; read by the <c>mqtt-ingestion</c> health check.</summary>
internal sealed class IngestionState
{
    private volatile MqttConnection? _connection;

    /// <summary>
    /// True once the broker granted the <c>$share</c> subscription. Before that, a device's QoS 1 publish is answered
    /// with <c>NoMatchingSubscribers</c> and the message is dropped, so a readiness probe must wait for this.
    /// </summary>
    public bool IsListening => _connection?.IsReady == true;

    public void Attach(MqttConnection connection) => _connection = connection;

    public void Detach() => _connection = null;
}

internal sealed class IngestionHealthCheck(IngestionState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(state.IsListening
            ? HealthCheckResult.Healthy("Subscribed to device telemetry.")
            : HealthCheckResult.Unhealthy("Not subscribed to device telemetry (broker unreachable or still starting)."));
}
