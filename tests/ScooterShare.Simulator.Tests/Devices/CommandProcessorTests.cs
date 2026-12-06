using ScooterShare.Simulator.Devices;
using ScooterShare.Telemetry.Contracts.Commands;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

namespace ScooterShare.Simulator.Tests.Devices;

/// <summary>The firmware contract for commands (ARCHITECTURE.md §9.2.2).</summary>
[Trait("Category", "Unit")]
public sealed class CommandProcessorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Process_WhenUnlockArrives_UnlocksAndAnswersOk()
    {
        // Arrange
        var state = NewState();

        // Act
        var outcome = CommandProcessor.Process(Command(DeviceCommandTypes.Unlock), state, Now, remember: 10, out var executed);

        // Assert
        executed.ShouldBeTrue();
        outcome.Result.ShouldBe(DeviceCommandResults.Ok);
        state.Locked.ShouldBeFalse();
    }

    [Fact]
    public void Process_WhenSameCommandIsResent_RepeatsTheAnswerWithoutRunningItAgain()
    {
        // Arrange: unlock, then a lock by hand (the rider parks); then the unlock's resend arrives
        var state = NewState();
        var unlock = Command(DeviceCommandTypes.Unlock);
        var first = CommandProcessor.Process(unlock, state, Now, remember: 10, out _);
        state.Locked = true;

        // Act
        var repeat = CommandProcessor.Process(unlock, state, Now.AddSeconds(3), remember: 10, out var executed);

        // Assert: the scooter stays locked; the answer is the same one
        executed.ShouldBeFalse();
        repeat.ShouldBe(first);
        state.Locked.ShouldBeTrue();
    }

    [Fact]
    public void Process_WhenCommandArrivesAfterItsDeadline_RejectsAsExpiredAndDoesNotRunIt()
    {
        // Arrange
        var state = NewState();
        var late = Command(DeviceCommandTypes.Unlock) with { ExpiresAt = Now.AddSeconds(-1) };

        // Act
        var outcome = CommandProcessor.Process(late, state, Now, remember: 10, out var executed);

        // Assert
        executed.ShouldBeFalse();
        outcome.Result.ShouldBe(DeviceCommandResults.Rejected);
        outcome.Reason.ShouldBe(DeviceCommandRejections.Expired);
        state.Locked.ShouldBeTrue();
    }

    [Theory]
    [InlineData(12, DeviceCommandResults.Ok)]
    [InlineData(0, DeviceCommandResults.Rejected)]
    public void Process_WhenSpeedLimitArrives_AppliesOnlyAPositiveLimit(int maxKph, string expected)
    {
        // Arrange
        var state = NewState();
        var command = Command(DeviceCommandTypes.SetSpeedLimit) with { Args = new CommandArgs { MaxKph = maxKph } };

        // Act
        var outcome = CommandProcessor.Process(command, state, Now, remember: 10, out _);

        // Assert
        outcome.Result.ShouldBe(expected);
        state.MaxKph.ShouldBe(expected == DeviceCommandResults.Ok ? maxKph : null);
    }

    [Fact]
    public void Process_WhenMoreCommandsThanRemembered_ForgetsTheOldest()
    {
        // Arrange
        var state = NewState();

        // Act
        for (var i = 0; i < 5; i++)
        {
            CommandProcessor.Process(Command(DeviceCommandTypes.Beep), state, Now, remember: 3, out _);
        }

        // Assert
        state.ProcessedCommands.Count.ShouldBe(3);
    }

    private static DeviceState NewState() => new() { VehicleId = Guid.CreateVersion7(), Epoch = 1, Lat = 40.99, Lon = 29.03, BatteryPct = 80 };

    private static CommandPayload Command(string type) => new()
    {
        V = MqttPayloads.CurrentVersion,
        CommandId = Guid.CreateVersion7(),
        Type = type,
        IssuedAt = Now,
        ExpiresAt = Now.AddSeconds(15),
        TtlSeconds = 15,
    };
}
