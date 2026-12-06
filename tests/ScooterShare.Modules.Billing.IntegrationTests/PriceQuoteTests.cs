using Microsoft.Extensions.DependencyInjection;
using ScooterShare.Modules.Billing.Contracts;
using ScooterShare.Modules.Billing.Payments;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Identity.Contracts;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Billing.IntegrationTests;

/// <summary><see cref="IBillingModuleApi"/>: which plan a vehicle type is quoted (K28).</summary>
[Collection(BillingApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class PriceQuoteTests(BillingApiFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "billing");
    private readonly BillingTestData _data = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task GetQuote_WhenTheTypeHasItsOwnPlan_PrefersItOverTheDefault()
    {
        // Arrange
        var type = VehicleTypeId.New();
        await _data.AddPlanAsync(vehicleTypeId: null, preAuthMinor: 10_000);
        var own = await _data.AddPlanAsync(type.Value, preAuthMinor: 20_000);

        // Act
        var quote = await QuoteAsync(type);

        // Assert
        quote!.PricingPlanId.ShouldBe(own.Id.Value);
        quote.PreAuthorization.Minor.ShouldBe(20_000);
    }

    [Fact]
    public async Task GetQuote_WhenTheTypeHasNoPlan_FallsBackToTheDefault()
    {
        // Arrange
        var fallback = await _data.AddPlanAsync(vehicleTypeId: null, preAuthMinor: 10_000);
        await _data.AddPlanAsync(Guid.CreateVersion7(), preAuthMinor: 20_000);

        // Act
        var quote = await QuoteAsync(VehicleTypeId.New());

        // Assert
        quote!.PricingPlanId.ShouldBe(fallback.Id.Value);
        quote.UnlockFee.Minor.ShouldBe(1000);
        quote.PerMinute.Minor.ShouldBe(350);
    }

    [Fact]
    public async Task GetQuote_WhenTheOnlyPlanHasEnded_ReturnsNull()
    {
        // Arrange
        await _data.AddPlanAsync(null, 10_000, validFrom: BillingTestData.LongAgo, validTo: BillingTestData.LongAgo.AddDays(1));

        // Act
        var quote = await QuoteAsync(VehicleTypeId.New());

        // Assert
        quote.ShouldBeNull();
    }

    [Fact]
    public async Task HasValidPaymentMethod_IsTrueOnlyWithADefaultCard()
    {
        // Arrange
        var withCard = UserId.New();
        await _data.AddCardAsync(withCard, FakePaymentProvider.VisaToken);

        // Act
        await using var scope = fixture.Services.CreateAsyncScope();
        var api = scope.ServiceProvider.GetRequiredService<IBillingModuleApi>();

        // Assert
        (await api.HasValidPaymentMethodAsync(withCard, Ct)).ShouldBeTrue();
        (await api.HasValidPaymentMethodAsync(UserId.New(), Ct)).ShouldBeFalse();
    }

    private async Task<PriceQuote?> QuoteAsync(VehicleTypeId type)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IBillingModuleApi>().GetQuoteAsync(type, Ct);
    }
}
