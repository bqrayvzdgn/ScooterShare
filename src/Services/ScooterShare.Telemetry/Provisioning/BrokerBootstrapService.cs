using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ScooterShare.Telemetry.Mqtt;

namespace ScooterShare.Telemetry.Provisioning;

/// <summary>
/// Sets up the broker's roles and the Telemetry service's own client once at startup, retrying until the broker is
/// reachable. It runs in the background so a broker outage does not stop the host from starting; until it finishes
/// <c>/health</c> reports <c>broker-access</c> as unhealthy, and device provisioning fails and is retried by MassTransit.
/// </summary>
internal sealed partial class BrokerBootstrapService(
    BrokerAccessManager brokerAccess,
    BrokerBootstrapState state,
    IOptions<MqttOptions> options,
    TimeProvider timeProvider,
    ILogger<BrokerBootstrapService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var role in BrokerAccessPolicy.All)
                {
                    await brokerAccess.EnsureRoleAsync(role, stoppingToken);
                }

                await brokerAccess.EnsureClientAsync(
                    settings.ServiceUsername,
                    settings.ServicePassword,
                    "Telemetry service",
                    [BrokerAccessPolicy.TelemetryServiceRole],
                    stoppingToken);

                state.MarkReady();
                LogReady(logger, BrokerAccessPolicy.All.Count);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // Broker down, wrong admin password, a timeout: log and try again; never crash the host.
                LogRetry(logger, ex, settings.ReconnectDelay);
                await Task.Delay(settings.ReconnectDelay, timeProvider, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Broker access ready: {RoleCount} roles and the service client are in place")]
    private static partial void LogReady(ILogger logger, int roleCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Broker access setup failed; retrying in {Delay}")]
    private static partial void LogRetry(ILogger logger, Exception exception, TimeSpan delay);
}

/// <summary>Whether <see cref="BrokerBootstrapService"/> has finished; read by the health check.</summary>
internal sealed class BrokerBootstrapState
{
    private volatile bool _ready;

    public bool IsReady => _ready;

    public void MarkReady() => _ready = true;
}

internal sealed class BrokerAccessHealthCheck(BrokerBootstrapState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(state.IsReady
            ? HealthCheckResult.Healthy("Broker roles and service client are in place.")
            : HealthCheckResult.Unhealthy("Broker roles not set up yet (broker unreachable or still starting)."));
}
