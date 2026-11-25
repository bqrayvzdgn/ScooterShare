using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.BuildingBlocks.Tests.Contracts;

[Trait("Category", "Unit")]
public sealed class MoneyTests
{
    [Fact]
    public void Add_SameCurrency_SumsMinorUnits()
    {
        // Arrange
        var a = new Money(1_250, "try");
        var b = new Money(750, "TRY");

        // Act
        var sum = a + b;

        // Assert
        sum.ShouldBe(new Money(2_000, "TRY"));
    }

    [Fact]
    public void Add_DifferentCurrencies_Throws()
    {
        // Arrange
        var a = new Money(100, "TRY");
        var b = new Money(100, "EUR");

        // Act / Assert
        Should.Throw<InvalidOperationException>(() => a + b);
    }

    [Fact]
    public void Multiply_ByMinutes_UsesIntegerArithmetic()
    {
        // Arrange
        var perMinute = new Money(399, "TRY");

        // Act
        var total = perMinute * 13;

        // Assert
        total.Minor.ShouldBe(5_187);
    }

    [Fact]
    public void Multiply_WhenOverflowing_Throws()
    {
        // Arrange
        var huge = new Money(long.MaxValue, "TRY");

        // Act / Assert
        Should.Throw<OverflowException>(() => huge * 2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TL")]
    [InlineData("EURO")]
    public void Constructor_InvalidCurrency_Throws(string currency)
    {
        // Act / Assert
        Should.Throw<ArgumentException>(() => new Money(1, currency));
    }
}
