using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ScooterShare.Modules.Billing;

internal static class BillingTelemetry
{
    public static readonly ActivitySource ActivitySource = new(BillingModule.TelemetryName);

    private static readonly Meter Meter = new(BillingModule.TelemetryName);

    /// <summary>Tagged with <c>outcome</c>: authorized, declined, no_payment_method, pricing_plan_not_found.</summary>
    public static readonly Counter<long> Authorizations = Meter.CreateCounter<long>(
        "billing.authorizations", unit: "{authorization}", description: "Pre-authorization attempts by outcome.");

    public static readonly Counter<long> Releases = Meter.CreateCounter<long>(
        "billing.releases", unit: "{release}", description: "Pre-authorizations given back to the rider.");

    public static readonly Histogram<double> ProviderLatency = Meter.CreateHistogram<double>(
        "billing.provider.latency", unit: "ms", description: "Time the payment provider took to answer a hold request.");
}
