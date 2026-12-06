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
}
