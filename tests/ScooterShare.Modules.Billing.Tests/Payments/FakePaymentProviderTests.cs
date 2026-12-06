using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Billing.Payments;

namespace ScooterShare.Modules.Billing.Tests.Payments;

/// <summary>The fake must behave like a real provider where our code relies on it: idempotency keys and declines.</summary>
[Trait("Category", "Unit")]
public sealed class FakePaymentProviderTests
{
    private static readonly Money Amount = new(10_000, "TRY");

    private readonly FakePaymentProvider _provider = new(Options.Create(new FakePaymentProviderOptions()), new FakeTimeProvider());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AuthorizeAsync_WhenSameKeyIsSentAgain_ReturnsTheFirstHold()
    {
        // Act
        var first = await _provider.AuthorizeAsync(FakePaymentProvider.VisaToken, Amount, "r1:authorize", Ct);
        var second = await _provider.AuthorizeAsync(FakePaymentProvider.VisaToken, Amount, "r1:authorize", Ct);

        // Assert
        first.Approved.ShouldBeTrue();
        second.ShouldBe(first);
        _provider.CallsFor("r1:authorize").ShouldBe(2);
    }

    [Fact]
    public async Task AuthorizeAsync_WhenCardDeclines_ReturnsADeclineNotAnException()
    {
        // Act
        var result = await _provider.AuthorizeAsync(FakePaymentProvider.DeclineToken, Amount, "r2:authorize", Ct);

        // Assert
        result.Approved.ShouldBeFalse();
        result.DeclineCode.ShouldBe(FakePaymentProvider.DeclineCode);
    }

    [Fact]
    public async Task ReleaseAsync_FreesTheHoldOnce()
    {
        // Arrange
        var hold = await _provider.AuthorizeAsync(FakePaymentProvider.VisaToken, Amount, "r3:authorize", Ct);

        // Act
        await _provider.ReleaseAsync(hold.AuthorizationId!, "r3:release", Ct);
        await _provider.ReleaseAsync(hold.AuthorizationId!, "r3:release", Ct);

        // Assert
        _provider.IsHeld(hold.AuthorizationId!).ShouldBeFalse();
    }

    [Fact]
    public async Task DescribeCardAsync_WhenTokenIsUnknown_ReturnsNull()
    {
        // Act
        var card = await _provider.DescribeCardAsync("tok_nope", Ct);

        // Assert
        card.ShouldBeNull();
    }

    [Fact]
    public async Task AuthorizeAsync_WhenFailureRateIsOne_ThrowsUnavailable()
    {
        // Arrange
        var flaky = new FakePaymentProvider(Options.Create(new FakePaymentProviderOptions { FailureRate = 1 }), new FakeTimeProvider());

        // Act / Assert
        await Should.ThrowAsync<PaymentProviderUnavailableException>(
            () => flaky.AuthorizeAsync(FakePaymentProvider.VisaToken, Amount, "r4:authorize", Ct));
    }
}
