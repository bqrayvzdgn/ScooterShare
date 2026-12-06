using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Modules.Billing.Payments;

/// <summary>Bound from <c>Billing:FakeProvider</c>: lets a demo or a chaos test make the provider slow or flaky.</summary>
internal sealed class FakePaymentProviderOptions
{
    public const string SectionName = "Billing:FakeProvider";

    /// <summary>Added to every call, like a network round trip.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:00:30")]
    public TimeSpan Latency { get; set; }

    /// <summary>Share of calls (0..1) that fail with <see cref="PaymentProviderUnavailableException"/>.</summary>
    [Range(0.0, 1.0)]
    public double FailureRate { get; set; }
}
