using ScooterShare.Telemetry.Commands;
using ScooterShare.Telemetry.Contracts.Commands;

namespace ScooterShare.Telemetry.Tests.Commands;

/// <summary>The gateway's command life cycle (ARCHITECTURE.md §9.2): resends, deadline, first answer wins.</summary>
[Trait("Category", "Unit")]
public sealed class DeviceCommandTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly ResendPolicy Policy = new(TimeSpan.FromSeconds(3), MaxResends: 3);

    [Fact]
    public void MarkSent_WhenResendsLeft_SchedulesTheNextAttemptAfterTheInterval()
    {
        // Arrange
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(15));

        // Act
        command.MarkSent(Now, Policy);

        // Assert
        command.Status.ShouldBe(DeviceCommandStatus.Sent);
        command.Attempts.ShouldBe(1);
        command.NextAttemptAt.ShouldBe(Now.AddSeconds(3));
    }

    [Fact]
    public void MarkSent_AfterTheLastResend_WaitsForTheDeadline()
    {
        // Arrange: first publish + 3 resends
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(15));
        for (var i = 0; i < 3; i++)
        {
            command.MarkSent(Now.AddSeconds(i * 3), Policy);
        }

        // Act
        command.MarkSent(Now.AddSeconds(9), Policy);

        // Assert: four publishes in all, then only the expiry is left
        command.Attempts.ShouldBe(4);
        command.NextAttemptAt.ShouldBe(command.ExpiresAt);
    }

    [Fact]
    public void MarkSent_WhenDeadlineIsCloserThanTheInterval_NeverSchedulesPastIt()
    {
        // Arrange
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(2));

        // Act
        command.MarkSent(Now, Policy);

        // Assert
        command.NextAttemptAt.ShouldBe(Now.AddSeconds(2));
    }

    [Fact]
    public void Expire_WhenDeadlinePassedWithoutAnswer_RaisesExpiredOnce()
    {
        // Arrange
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(15));
        command.MarkSent(Now, Policy);

        // Act
        var first = command.Expire(Now.AddSeconds(15));
        var second = command.Expire(Now.AddSeconds(16));

        // Assert
        first.ShouldBeTrue();
        second.ShouldBeFalse();
        command.Status.ShouldBe(DeviceCommandStatus.Expired);
        command.DomainEvents.OfType<DeviceCommandExpiredDomainEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Expire_BeforeTheDeadline_DoesNothing()
    {
        // Arrange
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(15));

        // Act
        var expired = command.Expire(Now.AddSeconds(14));

        // Assert
        expired.ShouldBeFalse();
        command.IsOpen.ShouldBeTrue();
        command.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Acknowledge_WhenTheDeviceAnswersEveryResend_RaisesOnlyForTheFirstAnswer()
    {
        // Arrange
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(15));
        command.MarkSent(Now, Policy);

        // Act
        var first = command.Acknowledge(DeviceCommandResults.Ok, null, Now.AddSeconds(1), Now.AddSeconds(1));
        var repeat = command.Acknowledge(DeviceCommandResults.Ok, null, Now.AddSeconds(4), Now.AddSeconds(4));

        // Assert
        first.ShouldBeTrue();
        repeat.ShouldBeFalse();
        command.Status.ShouldBe(DeviceCommandStatus.Acknowledged);
        command.IsOpen.ShouldBeFalse();
        var acknowledged = command.DomainEvents.OfType<DeviceCommandAcknowledgedDomainEvent>().ShouldHaveSingleItem();
        acknowledged.AfterExpiry.ShouldBeFalse();
    }

    [Fact]
    public void Acknowledge_WhenAnswerArrivesAfterExpiry_IsStillPublishedAndMarkedLate()
    {
        // Arrange: §9.2.6 — the scooter really unlocked, but its answer was too late
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(15));
        command.MarkSent(Now, Policy);
        command.Expire(Now.AddSeconds(15));

        // Act
        var recorded = command.Acknowledge(DeviceCommandResults.Ok, null, Now.AddSeconds(16), Now.AddSeconds(16));

        // Assert
        recorded.ShouldBeTrue();
        command.Status.ShouldBe(DeviceCommandStatus.Acknowledged);
        command.DomainEvents.OfType<DeviceCommandAcknowledgedDomainEvent>().ShouldHaveSingleItem().AfterExpiry.ShouldBeTrue();
    }

    [Fact]
    public void MarkSent_AfterTheAnswer_ChangesNothing()
    {
        // Arrange
        var command = NewCommand(expiresIn: TimeSpan.FromSeconds(15));
        command.MarkSent(Now, Policy);
        command.Acknowledge(DeviceCommandResults.Ok, null, Now, Now);

        // Act
        command.MarkSent(Now.AddSeconds(3), Policy);

        // Assert
        command.Attempts.ShouldBe(1);
        command.Status.ShouldBe(DeviceCommandStatus.Acknowledged);
    }

    private static DeviceCommand NewCommand(TimeSpan expiresIn) =>
        DeviceCommand.Request(Guid.CreateVersion7(), Guid.CreateVersion7(), DeviceCommandTypes.Unlock, null, Now + expiresIn, null, null, Now);
}
