using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Billing.Contracts;
using ScooterShare.Modules.Billing.Domain;

namespace ScooterShare.Modules.Billing.Infrastructure;

internal sealed class PaymentAuthorizedMapper : DomainEventMapper<PaymentAuthorizedDomainEvent>
{
    protected override IIntegrationEvent Map(PaymentAuthorizedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new PaymentAuthorized
        {
            RentalId = domainEvent.RentalId,
            AuthorizationId = domainEvent.AuthorizationId,
            AmountMinor = domainEvent.Amount.Minor,
            Currency = domainEvent.Amount.Currency,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

internal sealed class PaymentAuthorizationFailedMapper : DomainEventMapper<PaymentAuthorizationFailedDomainEvent>
{
    protected override IIntegrationEvent Map(PaymentAuthorizationFailedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new PaymentAuthorizationFailed
        {
            RentalId = domainEvent.RentalId,
            Reason = domainEvent.Reason,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
