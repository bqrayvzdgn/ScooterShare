using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Inbox;
using ScooterShare.Modules.Billing.Contracts;
using ScooterShare.Modules.Billing.Domain;
using ScooterShare.Modules.Billing.Payments;
using ScooterShare.Modules.Identity.Contracts;
using ScooterShare.Modules.Rentals.Contracts;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Billing.IntegrationTests;

/// <summary>
/// Step 4.1's done criterion: pre-authorization and release through real RabbitMQ, PostgreSQL and the Outbox/Inbox,
/// including "what if this message comes twice?" (CLAUDE.md, K28).
/// </summary>
[Collection(BillingApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class PaymentAuthorizationTests(BillingApiFixture fixture) : IAsyncLifetime
{
    private const long PreAuthMinor = 10_000;

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "billing");
    private readonly BillingTestData _data = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakePaymentProvider Provider => fixture.Services.GetRequiredService<FakePaymentProvider>();

    private ConsumedCounter Consumed => fixture.Services.GetRequiredService<ConsumedCounter>();

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RentalRequested_WhenRiderHasACard_HoldsThePlansPreAuthorizationAndTellsRentals()
    {
        // Arrange
        var plan = await _data.AddPlanAsync(vehicleTypeId: null, PreAuthMinor);
        var user = UserId.New();
        await _data.AddCardAsync(user, FakePaymentProvider.VisaToken);
        var requested = Requested(user, plan.Id.Value);

        // Act
        await PublishAsync(requested);

        // Assert
        var payment = await WaitForPaymentAsync(requested.RentalId);
        payment.Status.ShouldBe(PaymentStatus.Authorized);
        payment.AuthorizedMinor.ShouldBe(PreAuthMinor);
        Provider.IsHeld(payment.ProviderRef!).ShouldBeTrue();
        (await _data.OutboxForAsync<PaymentAuthorized>(requested.RentalId)).ShouldHaveSingleItem();
        (await _data.OutboxForAsync<PaymentAuthorizationFailed>(requested.RentalId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task RentalRequested_WhenTheSameEventArrivesTwice_HoldsOnce()
    {
        // Arrange: same EventId twice, as a redelivery after a lost acknowledgement would look
        var plan = await _data.AddPlanAsync(null, PreAuthMinor);
        var user = UserId.New();
        await _data.AddCardAsync(user, FakePaymentProvider.VisaToken);
        var requested = Requested(user, plan.Id.Value);
        var consumedBefore = Consumed.Of<RentalRequested>();

        // Act
        await PublishAsync(requested);
        await PublishAsync(requested);

        // Assert: both copies consumed, the Inbox let one through, the provider was asked once
        await WaitForConsumedAsync<RentalRequested>(consumedBefore + 2);
        (await _data.QueryAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == requested.EventId, Ct))).ShouldBe(1);
        Provider.CallsFor(Payment.AuthorizeKey(requested.RentalId)).ShouldBe(1);
        (await _data.OutboxForAsync<PaymentAuthorized>(requested.RentalId)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RentalRequested_WhenTheSameRentalArrivesUnderANewEventId_KeepsOnePayment()
    {
        // Arrange: a new EventId passes the Inbox, so the consumer itself must notice the existing payment
        var plan = await _data.AddPlanAsync(null, PreAuthMinor);
        var user = UserId.New();
        await _data.AddCardAsync(user, FakePaymentProvider.VisaToken);
        var first = Requested(user, plan.Id.Value);
        var second = first with { EventId = Guid.CreateVersion7() };

        // Act
        await PublishAsync(first);
        await WaitForPaymentAsync(first.RentalId);
        var consumedBefore = Consumed.Of<RentalRequested>();
        await PublishAsync(second);
        await WaitForConsumedAsync<RentalRequested>(consumedBefore + 1);

        // Assert
        (await _data.QueryAsync(db => db.Payments.CountAsync(p => p.RentalId == first.RentalId, Ct))).ShouldBe(1);
        Provider.CallsFor(Payment.AuthorizeKey(first.RentalId)).ShouldBe(1);
        (await _data.OutboxForAsync<PaymentAuthorized>(first.RentalId)).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(null, PaymentFailureReasons.NoPaymentMethod)]
    [InlineData(FakePaymentProvider.DeclineToken, PaymentFailureReasons.Declined)]
    public async Task RentalRequested_WhenNoHoldCanBePlaced_TellsRentalsWhy(string? cardToken, string expectedReason)
    {
        // Arrange
        var plan = await _data.AddPlanAsync(null, PreAuthMinor);
        var user = UserId.New();
        if (cardToken is not null)
        {
            await _data.AddCardAsync(user, cardToken);
        }

        var requested = Requested(user, plan.Id.Value);

        // Act
        await PublishAsync(requested);

        // Assert
        var payment = await WaitForPaymentAsync(requested.RentalId);
        payment.Status.ShouldBe(PaymentStatus.Failed);
        payment.FailureReason.ShouldBe(expectedReason);
        (await _data.OutboxForAsync<PaymentAuthorizationFailed>(requested.RentalId)).ShouldHaveSingleItem().Payload.ShouldContain(expectedReason);
        (await _data.OutboxForAsync<PaymentAuthorized>(requested.RentalId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task RentalRequested_WhenThePlanDoesNotExist_FailsWithPricingPlanNotFound()
    {
        // Arrange
        var user = UserId.New();
        await _data.AddCardAsync(user, FakePaymentProvider.VisaToken);
        var requested = Requested(user, Guid.CreateVersion7());

        // Act
        await PublishAsync(requested);

        // Assert
        var payment = await WaitForPaymentAsync(requested.RentalId);
        payment.FailureReason.ShouldBe(PaymentFailureReasons.PricingPlanNotFound);
    }

    [Fact]
    public async Task RentalUnlockFailed_WhenHoldExists_ReleasesItOnceEvenIfDeliveredTwice()
    {
        // Arrange
        var payment = await AuthorizedPaymentAsync();
        var unlockFailed = new RentalUnlockFailed
        {
            RentalId = payment.RentalId,
            VehicleId = Guid.CreateVersion7(),
            Reason = RentalUnlockFailureReasons.Timeout,
            OccurredAt = BillingTestData.LongAgo,
        };
        var consumedBefore = Consumed.Of<RentalUnlockFailed>();

        // Act: the same event, then the same rental under a new event id
        await PublishAsync(unlockFailed);
        await PublishAsync(unlockFailed);
        await PublishAsync(unlockFailed with { EventId = Guid.CreateVersion7() });
        await WaitForConsumedAsync<RentalUnlockFailed>(consumedBefore + 3);

        // Assert: the copies under different event ids may run at the same moment and both ask the provider; the
        // shared idempotency key makes that one release, and xmin lets only one of them save "released".
        (await _data.FindPaymentAsync(payment.RentalId))!.Status.ShouldBe(PaymentStatus.Released);
        Provider.IsHeld(payment.ProviderRef!).ShouldBeFalse();
        Provider.ReleasesOf(payment.ProviderRef!).ShouldBe(1);
        Provider.CallsFor(Payment.ReleaseKey(payment.RentalId)).ShouldBeInRange(1, 2);
    }

    [Fact]
    public async Task ReservationReleased_WhenHoldExists_ReleasesIt()
    {
        // Arrange
        var payment = await AuthorizedPaymentAsync();

        // Act
        await PublishAsync(new ReservationReleased
        {
            RentalId = payment.RentalId,
            VehicleId = Guid.CreateVersion7(),
            Reason = "expired",
            OccurredAt = BillingTestData.LongAgo,
        });

        // Assert
        await Eventually.UntilAsync(
            _ => _data.FindPaymentAsync(payment.RentalId),
            p => p!.Status == PaymentStatus.Released,
            Ct,
            because: "the expired reservation's hold should be released");
        Provider.IsHeld(payment.ProviderRef!).ShouldBeFalse();
    }

    [Fact]
    public async Task RentalUnlockFailed_WhenThePaymentHadFailed_DoesNothing()
    {
        // Arrange: no card, so nothing was ever held
        var plan = await _data.AddPlanAsync(null, PreAuthMinor);
        var requested = Requested(UserId.New(), plan.Id.Value);
        await PublishAsync(requested);
        await WaitForPaymentAsync(requested.RentalId);
        var consumedBefore = Consumed.Of<RentalUnlockFailed>();

        // Act
        await PublishAsync(new RentalUnlockFailed
        {
            RentalId = requested.RentalId,
            VehicleId = requested.VehicleId,
            Reason = RentalUnlockFailureReasons.Rejected,
            OccurredAt = BillingTestData.LongAgo,
        });
        await WaitForConsumedAsync<RentalUnlockFailed>(consumedBefore + 1);

        // Assert
        (await _data.FindPaymentAsync(requested.RentalId))!.Status.ShouldBe(PaymentStatus.Failed);
        Provider.CallsFor(Payment.ReleaseKey(requested.RentalId)).ShouldBe(0);
    }

    [Fact]
    public async Task UserRegistered_WhenDeliveredTwiceUnderDifferentEventIds_CreatesOneCustomer()
    {
        // Arrange
        var registered = new UserRegistered
        {
            UserId = Guid.CreateVersion7(),
            Email = "rider@example.com",
            DisplayName = "Rider",
            OccurredAt = BillingTestData.LongAgo,
        };
        var consumedBefore = Consumed.Of<UserRegistered>();

        // Act
        await PublishAsync(registered);
        await PublishAsync(registered with { EventId = Guid.CreateVersion7() });
        await WaitForConsumedAsync<UserRegistered>(consumedBefore + 2);

        // Assert
        var userId = new UserId(registered.UserId);
        (await _data.QueryAsync(db => db.Customers.CountAsync(c => c.UserId == userId, Ct))).ShouldBe(1);
    }

    private async Task<Payment> AuthorizedPaymentAsync()
    {
        var plan = await _data.AddPlanAsync(null, PreAuthMinor);
        var user = UserId.New();
        await _data.AddCardAsync(user, FakePaymentProvider.VisaToken);
        var requested = Requested(user, plan.Id.Value);
        await PublishAsync(requested);
        var payment = await WaitForPaymentAsync(requested.RentalId);
        payment.Status.ShouldBe(PaymentStatus.Authorized);
        return payment;
    }

    private static RentalRequested Requested(UserId user, Guid planId) => new()
    {
        RentalId = Guid.CreateVersion7(),
        UserId = user.Value,
        VehicleId = Guid.CreateVersion7(),
        PricingPlanId = planId,
        OccurredAt = BillingTestData.LongAgo,
    };

    private Task PublishAsync<T>(T message)
        where T : class =>
        fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);

    private async Task<Payment> WaitForPaymentAsync(Guid rentalId) =>
        (await Eventually.UntilAsync(
            _ => _data.FindPaymentAsync(rentalId),
            p => p is not null,
            Ct,
            because: "Billing should record the outcome of the pre-authorization"))!;

    private Task<int> WaitForConsumedAsync<T>(int count) =>
        Eventually.UntilAsync(
            _ => Task.FromResult(Consumed.Of<T>()),
            consumed => consumed >= count,
            Ct,
            because: $"every copy of {typeof(T).Name} should be consumed");
}
