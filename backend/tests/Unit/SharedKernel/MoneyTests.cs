using System.Text.Json;
using ServNova.SharedKernel;

namespace ServNova.Unit.Tests.SharedKernel;

/// <summary>Conventions "Montants": whole amount in the smallest unit + ISO 4217 currency, never a float.</summary>
public class MoneyTests
{
    [Fact]
    public void Keeps_the_amount_and_the_currency()
    {
        var money = new Money(15_000, "XAF");

        Assert.Equal(15_000, money.Amount);
        Assert.Equal("XAF", money.Currency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("xaf")]
    [InlineData("XA")]
    [InlineData("XAFF")]
    [InlineData("X1F")]
    [InlineData("€€€")]
    public void Refuses_a_currency_that_is_not_three_capital_letters(string currency)
    {
        Assert.Throws<ArgumentException>(() => { _ = new Money(100, currency); });
    }

    [Fact]
    public void Refuses_a_missing_currency()
    {
        Assert.Throws<ArgumentNullException>(() => { _ = new Money(100, null!); });
    }

    [Fact]
    public void Same_amount_in_two_currencies_is_not_the_same_money()
    {
        // XAF (Congo) and XOF (Senegal) are distinct currencies.
        Assert.NotEqual(new Money(1_000, "XAF"), new Money(1_000, "XOF"));
        Assert.Equal(new Money(1_000, "XAF"), new Money(1_000, "XAF"));
    }

    [Fact]
    public void Adds_and_subtracts_in_the_same_currency()
    {
        var a = new Money(1_500, "XAF");
        var b = new Money(500, "XAF");

        Assert.Equal(new Money(2_000, "XAF"), a + b);
        Assert.Equal(new Money(1_000, "XAF"), a - b);
        Assert.Equal(new Money(-1_000, "XAF"), b - a);
    }

    [Fact]
    public void Refuses_to_mix_currencies()
    {
        var xaf = new Money(1_000, "XAF");
        var xof = new Money(1_000, "XOF");

        Assert.Throws<InvalidOperationException>(() => { _ = xaf + xof; });
        Assert.Throws<InvalidOperationException>(() => { _ = xaf - xof; });
        Assert.Throws<InvalidOperationException>(() => { _ = xaf.CompareTo(xof); });
    }

    [Fact]
    public void An_overflow_is_an_error_not_a_silent_wrap_around()
    {
        var big = new Money(long.MaxValue, "XAF");

        Assert.Throws<OverflowException>(() => { _ = big + new Money(1, "XAF"); });
        Assert.Throws<OverflowException>(() => { _ = big.Multiply(2); });
    }

    [Fact]
    public void Multiplies_by_a_whole_quantity()
    {
        Assert.Equal(new Money(7_500, "XAF"), new Money(2_500, "XAF").Multiply(3));
        Assert.Equal(new Money(0, "XAF"), new Money(2_500, "XAF").Multiply(0));
    }

    [Fact]
    public void Zero_and_sign_helpers()
    {
        Assert.True(Money.Zero("XOF").IsZero);
        Assert.True(new Money(-1, "XOF").IsNegative);
        Assert.False(new Money(1, "XOF").IsNegative);
        Assert.Equal(new Money(-250, "XAF"), new Money(250, "XAF").Negate());
    }

    [Fact]
    public void Compares_amounts_of_the_same_currency()
    {
        var small = new Money(100, "XAF");
        var large = new Money(200, "XAF");

        Assert.True(small < large);
        Assert.True(large > small);
        Assert.True(small <= new Money(100, "XAF"));
        Assert.True(large >= new Money(200, "XAF"));
        Assert.Equal(-1, Math.Sign(small.CompareTo(large)));
    }

    [Fact]
    public void Is_written_the_same_way_on_every_machine()
    {
        Assert.Equal("1500000 XAF", new Money(1_500_000, "XAF").ToString());
    }

    [Fact]
    public void Matches_the_JSON_object_of_the_contract()
    {
        var json = JsonSerializer.Serialize(new Money(15_000, "XAF"), JsonSerializerOptions.Web);
        Assert.Equal("{\"amount\":15000,\"currency\":\"XAF\"}", json);

        var back = JsonSerializer.Deserialize<Money>("{\"amount\":15000,\"currency\":\"XAF\"}", JsonSerializerOptions.Web);
        Assert.Equal(new Money(15_000, "XAF"), back);
    }

    [Fact]
    public void Refuses_a_decimal_amount_in_JSON()
    {
        Assert.ThrowsAny<JsonException>(() =>
        {
            _ = JsonSerializer.Deserialize<Money>("{\"amount\":15000.5,\"currency\":\"XAF\"}", JsonSerializerOptions.Web);
        });
    }
}
