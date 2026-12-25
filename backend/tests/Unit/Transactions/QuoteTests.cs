using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Matching.Domain;
using ServNova.Modules.Transactions.Domain;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Transactions;

/// <summary>D91: the quote of the terms, and the supplementary quotes, without a database.</summary>
public sealed class QuoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);
    private readonly ManualTimeProvider _clock = new(Now);

    /// <summary>Two seals at 1 500 and one siphon at 4 000: 7 000.</summary>
    private static List<QuoteLine> Lines() => [new(1, " Joint ", 2, 1500), new(2, "Siphon", 1, 4000)];

    private static DomainException Refused(Action action) => Assert.Throws<DomainException>(action);

    private Prestation Prestation(long price, long? deposit, IEnumerable<QuoteLine>? quote) =>
        Modules.Transactions.Domain.Prestation.FromOrder(_clock, "SN-2026-000001", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Fuite",
            new FrozenTerms("Joint et siphon.", price, "XAF", deposit, null, null, Modality.ADomicile, null, null, null, 5), quote);

    [Theory]
    [InlineData(15000, 7000, null)]
    [InlineData(7000, null, null)]
    [InlineData(15000, 7001, "DEPOSIT_EXCEEDS_QUOTE")]
    [InlineData(6999, 1000, "QUOTE_EXCEEDS_PRICE")]
    public void The_deposit_never_exceeds_the_articles_nor_the_articles_the_price(long price, int? deposit, string? code)
    {
        if (code is null)
            Assert.Equal(7000, QuoteRules.Total(Prestation(price, deposit, Lines()).QuoteLines));
        else
            Assert.Equal(code, Refused(() => Prestation(price, deposit, Lines())).Code);
    }

    [Fact]
    public void Without_a_quote_a_deposit_only_stays_under_the_price()
    {
        Assert.Empty(Prestation(15000, 14999, null).QuoteLines);
        Assert.Equal("VALIDATION_FAILED", Refused(() => Prestation(15000, 15000, null)).Code);
    }

    [Theory]
    [InlineData(null, 1, 100L, "quote.designation")]
    [InlineData("  ", 1, 100L, "quote.designation")]
    [InlineData("Joint", 0, 100L, "quote.quantity")]
    [InlineData("Joint", 1000, 100L, "quote.quantity")]
    [InlineData("Joint", null, 100L, "quote.quantity")]
    [InlineData("Joint", 1, 0L, "quote.unitPrice")]
    [InlineData("Joint", 1, null, "quote.unitPrice")]
    public void A_line_needs_a_name_a_quantity_and_a_price(string? designation, int? quantity, long? price, string field) =>
        Assert.Equal(field, Assert.Single(Refused(() => _ = new QuoteLine(1, designation, quantity, price)).FieldErrors).Field);

    [Fact]
    public void A_proposal_keeps_its_quote_until_another_replaces_it()
    {
        var p = new Proposal(_clock, Guid.NewGuid(), Guid.NewGuid(), "XAF", new ProposalTerms(15000, 7000, null, null, null, Lines()));
        p.Update(_clock, new ProposalTerms(16000, 7000, null, null, null, p.QuoteLines));
        Assert.Equal(["Joint", "Siphon"], p.QuoteLines.Select(l => l.Designation));
        // A lighter quote no longer covers the deposit: nothing changes.
        Assert.Equal("DEPOSIT_EXCEEDS_QUOTE", Refused(() => p.Update(_clock, new ProposalTerms(16000, 7000, null, null, null, [new(1, "Joint", 1, 1500)]))).Code);
        Assert.Equal(2, p.QuoteLines.Count);
        p.Update(_clock, new ProposalTerms(16000, 7000, null, null, null, []));
        Assert.Empty(p.QuoteLines);
    }

    [Fact]
    public void A_supplementary_quote_is_answered_once()
    {
        var q = new SupplementaryQuote(_clock, Guid.NewGuid(), "XAF", " Tuyau percé ", Lines());
        Assert.Equal(("Tuyau percé", new Money(7000, "XAF"), QuoteStatus.EnAttente), (q.Reason, q.Total, q.Status));
        q.Refuse(_clock, "Trop cher");
        Assert.Equal((QuoteStatus.Refuse, "Trop cher", Now), (q.Status, q.RefusalReason, q.DecidedAt!.Value));
        Assert.Equal("QUOTE_NOT_PENDING", Refused(() => q.Accept(_clock)).Code);
        Assert.Equal("QUOTE_NOT_PENDING", Refused(() => q.Lapse(_clock)).Code);
        Assert.Equal("VALIDATION_FAILED", Refused(() => _ = new SupplementaryQuote(_clock, Guid.NewGuid(), "XAF", " ", Lines())).Code);
        Assert.Equal("VALIDATION_FAILED", Refused(() => _ = new SupplementaryQuote(_clock, Guid.NewGuid(), "XAF", "Tuyau", [])).Code);
    }

    [Fact]
    public void Quote_actions_need_a_scheduled_or_running_prestation_and_raise_its_version()
    {
        var p = Prestation(15000, null, null);
        Assert.Equal("INVALID_TRANSITION", Refused(() => p.RecordQuoteAction(_clock, Party.Provider, Party.Provider)).Code);
        p.AcceptTerms(_clock, Party.Client, null);
        Assert.Equal("FORBIDDEN", Refused(() => p.RecordQuoteAction(_clock, Party.Client, Party.Provider)).Code);
        p.RecordQuoteAction(_clock, Party.Provider, Party.Provider);
        Assert.Equal((2, PrestationStatus.Planifiee), (p.Version, p.Status));
    }
}
