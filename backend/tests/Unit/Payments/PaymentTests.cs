using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Payments.Domain;
using ServNova.Modules.Payments.Infrastructure;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Payments;

/// <summary>The payment machine and the commission (state machine, sections 4 and 5; D53, D54), without a database.</summary>
public sealed class PaymentTests
{
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero));
    private readonly Guid _client = Guid.NewGuid();
    private readonly Guid _provider = Guid.NewGuid();

    private Payment New(long amount = 8000, decimal rate = 5) =>
        new(_clock, Guid.NewGuid(), "SN-2026-000001", _client, _provider, PaymentNature.Solde, new Money(amount, "XAF"), rate);

    private static string CodeOf(Action action) => Assert.Throws<DomainException>(action).Code;

    private Payment Confirmed(long amount = 8000, decimal rate = 5)
    {
        var p = New(amount, rate);
        p.Declare(_clock, _client, PaymentMode.Especes, null);
        p.Confirm(_clock, _provider);
        return p;
    }

    [Fact]
    public void Only_the_client_declares_and_only_the_beneficiary_confirms()
    {
        var p = New();
        Assert.Equal(PaymentStatus.Attendu, p.Status);
        Assert.Equal("FORBIDDEN", CodeOf(() => p.Declare(_clock, _provider, PaymentMode.Especes, null)));
        Assert.Equal("PAYMENT_NOT_ALLOWED_STATE", CodeOf(() => p.Confirm(_clock, _provider)));
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => p.Declare(_clock, _client, PaymentMode.MobileMoney, null)));
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => p.Declare(_clock, _client, PaymentMode.Especes, MobileMoneyOperator.MTN)));

        Assert.Equal(new PaymentTransition(PaymentStatus.Attendu, PaymentStatus.Declare), p.Declare(_clock, _client, PaymentMode.MobileMoney, MobileMoneyOperator.Airtel));
        Assert.Equal("NOT_BENEFICIARY", CodeOf(() => p.Confirm(_clock, _client)));
        Assert.Equal("PAYMENT_NOT_ALLOWED_STATE", CodeOf(() => p.Declare(_clock, _client, PaymentMode.Especes, null)));
        Assert.Equal(PaymentStatus.Conteste, p.ReportNotReceived(_clock, _provider).To);
        Assert.Equal(PaymentStatus.Declare, p.Declare(_clock, _client, PaymentMode.Especes, null).To);
        Assert.Null(p.Operator);
        Assert.Equal(PaymentStatus.Confirme, p.Confirm(_clock, _provider).To);
        Assert.Equal(4, p.Version);
        Assert.Equal("PAYMENT_NOT_ALLOWED_STATE", CodeOf(() => p.ReportNotReceived(_clock, _provider)));
    }

    [Theory]
    [InlineData(8000, 5, 400)]
    [InlineData(15000, 5, 750)]
    [InlineData(999, 5, 49)] // rounded down to the franc
    [InlineData(1001, 2.5, 25)]
    [InlineData(19, 5, 0)]
    public void The_commission_is_the_rate_of_the_part_rounded_down(long baseAmount, decimal rate, long expected) =>
        Assert.Equal(expected, Commission.Compute(baseAmount, rate));

    [Fact]
    public void A_rate_with_more_than_two_decimals_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Commission.Compute(1000, 5.125m));

    [Fact]
    public void The_first_operations_are_exempted_then_the_commission_is_due_until_settled()
    {
        Assert.Equal(CommissionStatus.Exoneree, Commission.For(_clock, Confirmed(), 1, 2).Status);
        Assert.Equal(CommissionStatus.Exoneree, Commission.For(_clock, Confirmed(), 2, 2).Status);
        var due = Commission.For(_clock, Confirmed(), 3, 2);
        Assert.Equal(CommissionStatus.Due, due.Status);
        Assert.Equal(400, due.Amount);
        Assert.Equal(_clock.GetUtcNow(), due.DueAt);
        due.Settle(_clock);
        Assert.Equal(CommissionStatus.Reglee, due.Status);
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => due.Settle(_clock)));

        // Nothing to collect: settled at once, so it never blocks.
        Assert.Equal(CommissionStatus.Reglee, Commission.For(_clock, Confirmed(amount: 10), 3, 2).Status);
        Assert.Throws<InvalidOperationException>(() => Commission.For(_clock, New(), 1, 2));
    }

    [Fact]
    public void A_mandate_and_its_debits_ignore_replayed_answers()
    {
        var mandate = new Mandate(_clock, _provider, MobileMoneyOperator.MTN, MobileNumbers.Mask("+242061234541"));
        Assert.Equal("06 ••• •• 41", mandate.MaskedNumber);
        Assert.True(mandate.Approve(_clock, null, null));
        Assert.False(mandate.Approve(_clock, null, null));
        Assert.False(mandate.End(_clock, MandateStatus.Refuse));

        var commission = Commission.For(_clock, Confirmed(), 3, 2);
        var first = new CollectionAttempt(_clock, commission, mandate, 1);
        Assert.Equal(first.IdempotencyKey, new CollectionAttempt(_clock, commission, mandate, 1).IdempotencyKey);
        Assert.True(first.Fail(_clock, null, null));
        Assert.Equal("erreur technique", first.Cause);
        Assert.False(first.Succeed(_clock, "x"));
        var second = new CollectionAttempt(_clock, commission, mandate, 2);
        Assert.NotEqual(first.IdempotencyKey, second.IdempotencyKey);
        Assert.True(second.Succeed(_clock, "OP-1"));

        Assert.True(mandate.End(_clock, MandateStatus.Revoque));
        Assert.Throws<InvalidOperationException>(() => new CollectionAttempt(_clock, commission, mandate, 3));
    }

    [Theory]
    [InlineData("+242 06 123 45 41", "+242061234541")]
    [InlineData("0612", null)]
    [InlineData("+242-05-123-45-67", "+242051234567")]
    public void Mobile_numbers_are_normalized(string input, string? expected) => Assert.Equal(expected, MobileNumbers.Normalize(input));

    [Fact]
    public void Amounts_read_in_francs() => Assert.Equal("8\u202F000 FCFA", Amounts.Format(new Money(8000, "XAF")));
}
