using System.Globalization;

namespace ScooterShare.BuildingBlocks.Contracts;

/// <summary>
/// Money in minor units (kuruş/cents) — never <c>double</c>/<c>float</c>.
/// </summary>
public readonly record struct Money
{
    public Money(long minor, string currency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        if (currency.Length != 3)
        {
            throw new ArgumentException("Currency must be an ISO 4217 three-letter code.", nameof(currency));
        }

        Minor = minor;
        Currency = currency.ToUpperInvariant();
    }

    public long Minor { get; init; }

    public string Currency { get; init; }

    public static Money Zero(string currency) => new(0, currency);

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(checked(Minor + other.Minor), Currency);
    }

    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(checked(Minor - other.Minor), Currency);
    }

    public Money Multiply(long factor) => new(checked(Minor * factor), Currency);

    public static Money operator +(Money left, Money right) => left.Add(right);

    public static Money operator -(Money left, Money right) => left.Subtract(right);

    public static Money operator *(Money left, long factor) => left.Multiply(factor);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Minor} {Currency} (minor)");

    private void EnsureSameCurrency(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Cannot combine {Currency} with {other.Currency}.");
        }
    }
}
