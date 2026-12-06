using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Billing.Domain;
using ScooterShare.Modules.Billing.Infrastructure;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.IntegrationTests;

/// <summary>Arranges plans and cards straight in the database, and reads back what Billing stored.</summary>
internal sealed class BillingTestData(BillingApiFixture fixture)
{
    public static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task<PricingPlan> AddPlanAsync(Guid? vehicleTypeId, long preAuthMinor, DateTimeOffset? validFrom = null, DateTimeOffset? validTo = null)
    {
        var plan = PricingPlan.Create(
            vehicleTypeId,
            new Money(1000, "TRY"),
            new Money(350, "TRY"),
            new Money(preAuthMinor, "TRY"),
            validFrom ?? LongAgo,
            validTo).Value;
        await WriteAsync(db => db.PricingPlans.Add(plan));
        return plan;
    }

    public Task AddCardAsync(UserId userId, string token) =>
        WriteAsync(db => db.PaymentMethods.Add(PaymentMethod.Add(userId, token, "visa", "4242", isDefault: true, LongAgo)));

    public Task<Payment?> FindPaymentAsync(Guid rentalId) =>
        QueryAsync(db => db.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.RentalId == rentalId, Ct));

    /// <summary>Outbox rows of one event type that mention the rental (the payload is the serialized event).</summary>
    /// <remarks>The payload column is jsonb, so the text match happens here rather than in SQL.</remarks>
    public async Task<List<OutboxMessage>> OutboxForAsync<TEvent>(Guid rentalId)
    {
        var type = IntegrationEventSerializer.TypeName(typeof(TEvent));
        var rows = await QueryAsync(db => db.Set<OutboxMessage>().AsNoTracking().Where(m => m.Type == type).ToListAsync(Ct));
        return [.. rows.Where(m => m.Payload.Contains(rentalId.ToString(), StringComparison.Ordinal))];
    }

    public async Task<T> QueryAsync<T>(Func<BillingDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<BillingDbContext>());
    }

    private async Task WriteAsync(Action<BillingDbContext> change)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        change(db);
        await db.SaveChangesAsync(Ct);
    }
}
