using ScooterShare.BuildingBlocks.Infrastructure.Persistence;

namespace ScooterShare.BuildingBlocks.Tests.Persistence;

[Trait("Category", "Unit")]
public sealed class SnakeCaseEnumConverterTests
{
    public enum SampleState
    {
        Unknown,
        OnTrip,
        NonOperational,
    }

    private static readonly SnakeCaseEnumConverter<SampleState> Converter = new();

    [Theory]
    [InlineData(SampleState.Unknown, "unknown")]
    [InlineData(SampleState.OnTrip, "on_trip")]
    [InlineData(SampleState.NonOperational, "non_operational")]
    public void ConvertToProvider_WhenEnumValue_ReturnsSnakeCaseName(SampleState value, string expected)
    {
        // Act
        var stored = Converter.ConvertToProvider(value);

        // Assert
        stored.ShouldBe(expected);
    }

    [Theory]
    [InlineData("unknown", SampleState.Unknown)]
    [InlineData("on_trip", SampleState.OnTrip)]
    [InlineData("non_operational", SampleState.NonOperational)]
    public void ConvertFromProvider_WhenSnakeCaseName_ReturnsEnumValue(string stored, SampleState expected)
    {
        // Act
        var value = Converter.ConvertFromProvider(stored);

        // Assert
        value.ShouldBe(expected);
    }

    [Fact]
    public void ConvertFromProvider_WhenNameIsUnknown_Throws()
    {
        // Act & Assert: a value the code does not know means the data and the code disagree; fail loudly.
        Should.Throw<InvalidOperationException>(() => Converter.ConvertFromProvider("teleporting"));
    }
}
