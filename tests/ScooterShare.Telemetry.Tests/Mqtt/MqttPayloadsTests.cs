using System.Text;
using System.Text.Json;
using ScooterShare.Telemetry.Contracts.Mqtt.Payloads;

namespace ScooterShare.Telemetry.Tests.Mqtt;

/// <summary>The wire format is a contract with device firmware: field names must match ARCHITECTURE.md §11 exactly.</summary>
[Trait("Category", "Unit")]
public sealed class MqttPayloadsTests
{
    [Fact]
    public void Serialize_TelemetryPayload_UsesTheFieldNamesOfTheSpec()
    {
        // Arrange
        var payload = new TelemetryPayload
        {
            V = MqttPayloads.CurrentVersion,
            Epoch = 42,
            Seq = 18734,
            Ts = new DateTimeOffset(2026, 11, 25, 13, 44, 9, 120, TimeSpan.Zero),
            Lat = 40.99012,
            Lon = 29.02841,
            AccM = 6.5,
            SpeedKph = 17.2,
            Heading = 184,
            BatteryPct = 63,
            Locked = false,
        };

        // Act
        using var json = JsonDocument.Parse(MqttPayloads.Serialize(payload));

        // Assert
        json.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["v", "epoch", "seq", "ts", "lat", "lon", "accM", "speedKph", "heading", "batteryPct", "locked"],
            ignoreOrder: true);
        json.RootElement.GetProperty("v").GetInt32().ShouldBe(1);
    }

    [Fact]
    public void Serialize_WhenHeadingIsUnknown_LeavesTheFieldOut()
    {
        // Arrange: a parked scooter has no direction of travel
        var payload = new TelemetryPayload
        {
            V = 1, Epoch = 1, Seq = 1, Ts = DateTimeOffset.UnixEpoch, Lat = 0, Lon = 0, AccM = 5, SpeedKph = 0, BatteryPct = 50, Locked = true,
        };

        // Act
        var json = Encoding.UTF8.GetString(MqttPayloads.Serialize(payload));

        // Assert
        json.ShouldNotContain("heading");
    }

    [Fact]
    public void Deserialize_StatusPayloadFromDevice_ReadsOnlineFlag()
    {
        // Act
        var status = MqttPayloads.Deserialize<StatusPayload>("""{"v":1,"online":false}"""u8);

        // Assert
        status.ShouldNotBeNull();
        status.Online.ShouldBeFalse();
    }

    [Fact]
    public void Serialize_CommandPayload_UsesTheFieldNamesOfTheSpec()
    {
        // Arrange
        var issuedAt = new DateTimeOffset(2026, 11, 25, 13, 44, 10, TimeSpan.Zero);
        var payload = new CommandPayload
        {
            V = MqttPayloads.CurrentVersion,
            CommandId = Guid.CreateVersion7(),
            Type = "set_speed_limit",
            Args = new CommandArgs { MaxKph = 10 },
            IssuedAt = issuedAt,
            ExpiresAt = issuedAt.AddSeconds(15),
            TtlSeconds = 15,
        };

        // Act
        using var json = JsonDocument.Parse(MqttPayloads.Serialize(payload));

        // Assert
        json.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["v", "commandId", "type", "args", "issuedAt", "expiresAt", "ttlSeconds"],
            ignoreOrder: true);
        json.RootElement.GetProperty("args").GetProperty("maxKph").GetInt32().ShouldBe(10);
    }

    [Fact]
    public void Deserialize_CommandAckFromDevice_ReadsTheSpecExample()
    {
        // Act: the §11 example
        var ack = MqttPayloads.Deserialize<CommandAckPayload>(
            """{"v":1,"epoch":42,"seq":18735,"commandId":"0193a8f2-0000-7000-8000-000000000001","result":"rejected","reason":"expired","ts":"2026-11-25T13:44:10.840Z"}"""u8);

        // Assert
        ack.ShouldNotBeNull();
        ack.Seq.ShouldBe(18735);
        ack.CommandId.ShouldBe(Guid.Parse("0193a8f2-0000-7000-8000-000000000001"));
        ack.Result.ShouldBe("rejected");
        ack.Reason.ShouldBe("expired");
    }
}
