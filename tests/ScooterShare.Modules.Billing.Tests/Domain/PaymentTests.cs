using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Billing.Domain;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Billing.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class PaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Money PreAuth = new(10_000, "TRY");

    [Fact]
    public void Authorized_RaisesPaymentAuthorizedWithTheHeldAmount()
    {
        // Act
        var payment = Payment.Authorized(Guid.CreateVersion7(), UserId.New(), PreAuth, "auth_1", Now);

        // Assert
        payment.Status.ShouldBe(PaymentStatus.Authorized);
        payment.IdempotencyKey.ShouldBe(Payment.AuthorizeKey(payment.RentalId));
        var raised = payment.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<PaymentAuthorizedDomainEvent>();
        raised.Amount.ShouldBe(PreAuth);
        raised.AuthorizationId.ShouldBe("auth_1");
    }

    [Fact]
    public void Failed_RaisesPaymentAuthorizationFailedWithTheReason()
    {
        // Act
        var payment = Payment.Failed(Guid.CreateVersion7(), UserId.New(), "declined", PreAuth, Now);

        // Assert
        payment.Status.ShouldBe(PaymentStatus.Failed);
        payment.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<PaymentAuthorizationFailedDomainEvent>().Reason.ShouldBe("declined");
    }

    [Fact]
    public void Release_WhenAuthorized_MarksReleased()
    {
        // Arrange
        var payment = Payment.Authorized(Guid.CreateVersion7(), UserId.New(), PreAuth, "auth_1", Now);

        // Act
        var result = payment.Release(Now.AddMinutes(1));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Released);
        payment.UpdatedAt.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void Release_WhenAlreadyReleased_ReturnsInvalidTransition()
    {
        // Arrange
        var payment = Payment.Authorized(Guid.CreateVersion7(), UserId.New(), PreAuth, "auth_1", Now);
        payment.Release(Now);

        // Act
        var result = payment.Release(Now);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPaymentTransition);
    }

    [Fact]
    public void Release_WhenFailed_ReturnsInvalidTransition()
    {
        // Arrange: a failed payment never held anything
        var payment = Payment.Failed(Guid.CreateVersion7(), UserId.New(), "declined", PreAuth, Now);

        // Act
        var result = payment.Release(Now);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPaymentTransition);
    }
}
