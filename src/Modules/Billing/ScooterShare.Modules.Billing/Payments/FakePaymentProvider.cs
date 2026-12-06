using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Billing.Payments;

/// <summary>
/// In-memory stand-in for a real payment provider (ARCHITECTURE.md §1 "Kapsam dışı": no real payments). It behaves
/// like one where it matters: fixed test card tokens, declines, and idempotency keys that return the first answer.
/// </summary>
/// <remarks>Singleton; its memory is lost on restart, exactly the case the idempotency keys protect against in a real one.</remarks>
internal sealed class FakePaymentProvider(IOptions<FakePaymentProviderOptions> options, TimeProvider timeProvider) : IPaymentProvider
{
    /// <summary>Test card tokens, as a client SDK would return them.</summary>
    public const string VisaToken = "tok_visa";
    public const string MastercardToken = "tok_mastercard";

    /// <summary>A valid card whose issuer refuses every hold.</summary>
    public const string DeclineToken = "tok_decline";

    public const string DeclineCode = "card_declined";

    /// <summary>One million: <see cref="FakePaymentProviderOptions.FailureRate"/> is applied with this resolution.</summary>
    private const int FailureResolution = 1_000_000;

    private static readonly Dictionary<string, CardDetails> Cards = new(StringComparer.Ordinal)
    {
        [VisaToken] = new CardDetails("visa", "4242"),
        [MastercardToken] = new CardDetails("mastercard", "4444"),
        [DeclineToken] = new CardDetails("visa", "0002"),
    };

    private readonly ConcurrentDictionary<string, AuthorizationResult> _authorizations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _releases = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _heldAuthorizations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _callsPerKey = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _releasesPerAuthorization = new(StringComparer.Ordinal);

    /// <summary>How many times a key was sent (tests: "the provider was asked once").</summary>
    public int CallsFor(string idempotencyKey) => _callsPerKey.GetValueOrDefault(idempotencyKey);

    /// <summary>How many times money was actually given back for a hold; with idempotency keys this stays at 1.</summary>
    public int ReleasesOf(string authorizationId) => _releasesPerAuthorization.GetValueOrDefault(authorizationId);

    /// <summary>Whether a hold is currently in place.</summary>
    public bool IsHeld(string authorizationId) => _heldAuthorizations.ContainsKey(authorizationId);

    public async Task<CardDetails?> DescribeCardAsync(string token, CancellationToken cancellationToken)
    {
        await SimulateNetworkAsync(cancellationToken);
        return Cards.GetValueOrDefault(token);
    }

    public async Task<AuthorizationResult> AuthorizeAsync(string token, Money amount, string idempotencyKey, CancellationToken cancellationToken)
    {
        _callsPerKey.AddOrUpdate(idempotencyKey, 1, (_, calls) => calls + 1);
        await SimulateNetworkAsync(cancellationToken);

        return _authorizations.GetOrAdd(idempotencyKey, _ =>
        {
            if (!Cards.ContainsKey(token) || token == DeclineToken)
            {
                return AuthorizationResult.Decline(DeclineCode);
            }

            var authorizationId = string.Create(CultureInfo.InvariantCulture, $"auth_{Guid.CreateVersion7():N}");
            _heldAuthorizations[authorizationId] = 0;
            return AuthorizationResult.Approve(authorizationId);
        });
    }

    public async Task ReleaseAsync(string authorizationId, string idempotencyKey, CancellationToken cancellationToken)
    {
        _callsPerKey.AddOrUpdate(idempotencyKey, 1, (_, calls) => calls + 1);
        await SimulateNetworkAsync(cancellationToken);

        if (_releases.TryAdd(idempotencyKey, authorizationId))
        {
            _heldAuthorizations.TryRemove(authorizationId, out _);
            _releasesPerAuthorization.AddOrUpdate(authorizationId, 1, (_, count) => count + 1);
        }
    }

    private async Task SimulateNetworkAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.Latency > TimeSpan.Zero)
        {
            await Task.Delay(settings.Latency, timeProvider, cancellationToken);
        }

        if (settings.FailureRate > 0 && RandomNumberGenerator.GetInt32(FailureResolution) < settings.FailureRate * FailureResolution)
        {
            throw new PaymentProviderUnavailableException("The payment provider is unavailable (simulated).");
        }
    }
}
