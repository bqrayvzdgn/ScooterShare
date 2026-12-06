using System.Buffers;
using System.Text;
using ScooterShare.Telemetry.Ingestion;

namespace ScooterShare.Telemetry.Tests.Ingestion;

[Trait("Category", "Unit")]
public sealed class TelemetryMessageValidatorTests
{
    private static readonly Guid VehicleId = Guid.Parse("0193a8f2-0000-7000-8000-000000000001");
    private static readonly string Topic = $"v1/scooters/{VehicleId:D}/telemetry";
    private static readonly DateTimeOffset ReceivedAt = new(2026, 12, 6, 12, 0, 1, TimeSpan.Zero);

    private const string Valid = """
        {"v":1,"epoch":42,"seq":7,"ts":"2026-12-06T12:00:00Z","lat":40.99,"lon":29.03,"accM":6.5,"speedKph":0,"batteryPct":63,"locked":true}
        """;

    [Fact]
    public void Validate_WhenMessageIsValid_ReturnsTelemetryForTheTopicsVehicle()
    {
        // Act
        var reason = TelemetryMessageValidator.Validate(Topic, Payload(Valid), ReceivedAt, out var message);

        // Assert
        reason.ShouldBeNull();
        message.ShouldNotBeNull();
        message.VehicleId.ShouldBe(VehicleId);
        message.Payload.Seq.ShouldBe(7);
        message.ReceivedAt.ShouldBe(ReceivedAt);
    }

    [Theory]
    [InlineData("v1/scooters/not-a-guid/telemetry")]
    [InlineData("v2/scooters/0193a8f2-0000-7000-8000-000000000001/telemetry")]
    [InlineData("")]
    public void Validate_WhenTopicHasNoVehicleId_ReturnsTopic(string topic) =>
        TelemetryMessageValidator.Validate(topic, Payload(Valid), ReceivedAt, out _).ShouldBe(TelemetryMessageValidator.InvalidTopic);

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"v":1,"epoch":42}""")] // required fields missing
    public void Validate_WhenPayloadIsNotATelemetryReport_ReturnsJson(string json) =>
        TelemetryMessageValidator.Validate(Topic, Payload(json), ReceivedAt, out _).ShouldBe(TelemetryMessageValidator.InvalidJson);

    [Fact]
    public void Validate_WhenVersionIsUnknown_ReturnsVersion() =>
        TelemetryMessageValidator.Validate(Topic, Payload(Valid.Replace("\"v\":1", "\"v\":2", StringComparison.Ordinal)), ReceivedAt, out _)
            .ShouldBe(TelemetryMessageValidator.UnknownVersion);

    [Theory]
    [InlineData("\"batteryPct\":63", "\"batteryPct\":101")]
    [InlineData("\"lat\":40.99", "\"lat\":91")]
    [InlineData("\"accM\":6.5", "\"accM\":-1")]
    [InlineData("\"seq\":7", "\"seq\":-1")]
    public void Validate_WhenAValueIsOutOfRange_ReturnsRange(string from, string to) =>
        TelemetryMessageValidator.Validate(Topic, Payload(Valid.Replace(from, to, StringComparison.Ordinal)), ReceivedAt, out _)
            .ShouldBe(TelemetryMessageValidator.OutOfRange);

    private static ReadOnlySequence<byte> Payload(string json) => new(Encoding.UTF8.GetBytes(json));
}
