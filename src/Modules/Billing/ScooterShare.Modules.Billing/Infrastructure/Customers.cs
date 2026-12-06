using Microsoft.EntityFrameworkCore;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.Infrastructure;

internal static class Customers
{
    /// <summary>
    /// Creates the customer unless it exists. <c>ON CONFLICT DO NOTHING</c> makes the event consumer and the
    /// "add card" request safe to run in any order, even at the same moment.
    /// </summary>
    public static Task EnsureAsync(BillingDbContext db, UserId userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"INSERT INTO billing.customers (user_id, created_at) VALUES ({userId.Value}, {now}) ON CONFLICT (user_id) DO NOTHING",
            cancellationToken);
}
