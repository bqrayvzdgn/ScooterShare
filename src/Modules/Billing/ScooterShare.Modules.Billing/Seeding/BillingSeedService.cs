using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Billing.Domain;
using ScooterShare.Modules.Billing.Infrastructure;

namespace ScooterShare.Modules.Billing.Seeding;

/// <summary>Adds the default pricing plan (no vehicle type) when <see cref="BillingSeedOptions.Enabled"/> and none exists.</summary>
internal sealed class BillingSeedService(IServiceScopeFactory scopeFactory, IOptions<BillingSeedOptions> options, TimeProvider timeProvider) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        if (await db.PricingPlans.AnyAsync(p => p.VehicleTypeId == null, cancellationToken))
        {
            return;
        }

        var plan = PricingPlan.Create(
            vehicleTypeId: null,
            new Money(settings.UnlockFeeMinor, settings.Currency),
            new Money(settings.PerMinuteMinor, settings.Currency),
            new Money(settings.PreAuthorizationMinor, settings.Currency),
            timeProvider.GetUtcNow(),
            validTo: null);

        // The options are validated at startup, so a failure here is a bug.
        db.PricingPlans.Add(plan.IsSuccess ? plan.Value : throw new InvalidOperationException(plan.Error!.Message));
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
