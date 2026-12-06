using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.Domain;

/// <summary>
/// Billing's side of a user (<c>customers</c>): created from <c>UserRegistered</c>, or when the user adds a card
/// before that event has arrived (the two travel independently). A real provider would keep its customer id here.
/// </summary>
internal sealed class Customer
{
    public Customer(UserId userId, DateTimeOffset createdAt)
    {
        UserId = userId;
        CreatedAt = createdAt;
    }

    public UserId UserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
