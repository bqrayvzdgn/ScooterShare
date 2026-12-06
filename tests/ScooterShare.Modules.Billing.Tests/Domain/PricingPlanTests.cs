using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Billing.Domain;

namespace ScooterShare.Modules.Billing.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class PricingPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WhenValid_KeepsTheAmountsInMinorUnits()
    {
        // Act
        var plan = PricingPlan.Create(null, Try(1000), Try(350), Try(10_000), Now, null).Value;

        // Assert
        plan.UnlockFee.ShouldBe(Try(1000));
        plan.PerMinute.ShouldBe(Try(350));
        plan.PreAuthorization.ShouldBe(Try(10_000));
    }

    [Theory]
    [InlineData(-1, 350, 10_000)]
    [InlineData(1000, -1, 10_000)]
    [InlineData(1000, 350, 0)]
    public void Create_WhenAnAmountIsOutOfRange_Fails(long unlock, long perMinute, long preAuth)
    {
        // Act
        var result = PricingPlan.Create(null, Try(unlock), Try(perMinute), Try(preAuth), Now, null);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPricingPlan);
    }

    [Fact]
    public void Create_WhenCurrenciesDiffer_Fails()
    {
        // Act
        var result = PricingPlan.Create(null, Try(1000), new Money(350, "EUR"), Try(10_000), Now, null);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPricingPlan);
    }

    [Fact]
    public void Create_WhenItEndsBeforeItStarts_Fails()
    {
        // Act
        var result = PricingPlan.Create(null, Try(1000), Try(350), Try(10_000), Now, Now);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPricingPlan);
    }

    [Fact]
    public void IsActiveAt_IncludesStartAndExcludesEnd()
    {
        // Arrange
        var plan = PricingPlan.Create(null, Try(1000), Try(350), Try(10_000), Now, Now.AddDays(1)).Value;

        // Act / Assert
        plan.IsActiveAt(Now.AddTicks(-1)).ShouldBeFalse();
        plan.IsActiveAt(Now).ShouldBeTrue();
        plan.IsActiveAt(Now.AddDays(1)).ShouldBeFalse();
    }

    private static Money Try(long minor) => new(minor, "TRY");
}
