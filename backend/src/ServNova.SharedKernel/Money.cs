using System.Globalization;
using System.Text.Json.Serialization;

namespace ServNova.SharedKernel;

/// <summary>
/// An amount of money: a whole number in the smallest unit of the currency, plus its ISO 4217 code.
/// Never a floating point number (AGENTS.md). XAF (Congo) and XOF (Senegal) have no decimals and are
/// two distinct currencies. Serialized as <c>{"amount":15000,"currency":"XAF"}</c> (contract, "Montants").
/// </summary>
public readonly record struct Money : IComparable<Money>
{
    [JsonConstructor]
    public Money(long amount, string currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (!IsIsoCurrencyCode(currency))
            throw new ArgumentException("A currency is three capital letters (ISO 4217), for example XAF.", nameof(currency));
        Amount = amount;
        Currency = currency;
    }

    /// <summary>Whole number of the smallest currency unit (a franc for XAF and XOF).</summary>
    public long Amount { get; }

    public string Currency { get; }

    [JsonIgnore]
    public bool IsZero => Amount == 0;

    [JsonIgnore]
    public bool IsNegative => Amount < 0;

    public static Money Zero(string currency) => new(0, currency);

    public Money Add(Money other)
    {
        RequireSameCurrency(other);
        return new Money(checked(Amount + other.Amount), Currency);
    }

    public Money Subtract(Money other)
    {
        RequireSameCurrency(other);
        return new Money(checked(Amount - other.Amount), Currency);
    }

    public Money Multiply(long quantity) => new(checked(Amount * quantity), Currency);

    public Money Negate() => new(checked(-Amount), Currency);

    public int CompareTo(Money other)
    {
        RequireSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    public static Money operator +(Money left, Money right) => left.Add(right);

    public static Money operator -(Money left, Money right) => left.Subtract(right);

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    public override string ToString() => Amount.ToString(CultureInfo.InvariantCulture) + " " + Currency;

    private void RequireSameCurrency(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
            throw new InvalidOperationException($"Cannot combine {Currency} and {other.Currency}: they are different currencies.");
    }

    private static bool IsIsoCurrencyCode(string value) =>
        value.Length == 3 && value.All(c => c is >= 'A' and <= 'Z');
}
