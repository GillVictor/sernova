using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Transactions.Domain;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Transactions;

/// <summary>The closing transitions of a prestation (D76): contest, automatic validation, administrator's decision.</summary>
public sealed class PrestationClosureTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
    private readonly ManualTimeProvider _clock = new(Start);

    private Prestation Running()
    {
        var p = Prestation.FromOrder(_clock, "SN-2026-000001", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Réparation de fuite",
            new FrozenTerms("Joint et siphon.", 15000, "XAF", null, "2 h", Start.AddDays(1), Modality.ADomicile, null, null, null, 5));
        p.AcceptTerms(_clock, Party.Client, null);
        _clock.Advance(TimeSpan.FromDays(1));
        p.Start(_clock, Party.Provider, depositConfirmed: false);
        return p;
    }

    private Prestation Completed()
    {
        var p = Running();
        p.Complete(_clock, Party.Provider, hasEvidence: true, deliveryConfirmed: false, TimeSpan.FromHours(72));
        return p;
    }

    private static string CodeOf(Action action) => Assert.Throws<DomainException>(action).Code;

    [Fact]
    public void Either_party_contests_during_the_execution()
    {
        var p = Running();
        var t = p.Dispute(_clock, Party.Provider, "Accès refusé");
        Assert.Equal((PrestationStatus.EnCours, PrestationStatus.Contestee), (t.From, t.To));
        Assert.Equal("DISPUTE_ALREADY_OPEN", CodeOf(() => p.Dispute(_clock, Party.Client, "Encore")));
        Assert.Equal("FORBIDDEN", CodeOf(() => Running().Dispute(_clock, Party.Admin, "x")));
    }

    [Fact]
    public void Once_completed_only_the_client_contests_and_only_within_the_window()
    {
        var p = Completed();
        Assert.Equal("FORBIDDEN", CodeOf(() => p.Dispute(_clock, Party.Provider, "x")));
        Assert.Equal("REQUIRED", Assert.Throws<DomainException>(() => p.Dispute(_clock, Party.Client, " ")).FieldErrors.Single().Code);
        _clock.Advance(TimeSpan.FromHours(72));
        Assert.Equal("DISPUTE_WINDOW_CLOSED", CodeOf(() => p.Dispute(_clock, Party.Client, "Trop tard")));
    }

    [Fact]
    public void A_prestation_not_started_cannot_be_contested()
    {
        var p = Prestation.FromOrder(_clock, "SN-2026-000002", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Fuite",
            new FrozenTerms("x", 15000, "XAF", null, "2 h", Start.AddDays(1), Modality.ADomicile, null, null, null, 5));
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => p.Dispute(_clock, Party.Client, "x")));
    }

    [Fact]
    public void The_system_validates_only_after_the_deadline()
    {
        var p = Completed();
        _clock.Advance(TimeSpan.FromHours(71));
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => p.AutoValidate(_clock)));
        _clock.Advance(TimeSpan.FromHours(1));
        var t = p.AutoValidate(_clock);
        Assert.Equal((PrestationStatus.Validee, Party.System), (t.To, t.By));
    }

    [Fact]
    public void A_contested_prestation_is_decided_by_an_administrator_only()
    {
        var p = Completed();
        p.Dispute(_clock, Party.Client, "Non conforme");
        _clock.Advance(TimeSpan.FromDays(5));
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => p.AutoValidate(_clock)));
        Assert.Equal("FORBIDDEN", CodeOf(() => p.Decide(_clock, Party.Client, revoke: false, "x")));
        Assert.Equal(PrestationStatus.Revoquee, p.Decide(_clock, Party.Admin, revoke: true, "Révocation").To);
        Assert.True(p.IsFinal);
    }

    [Fact]
    public void The_conversation_is_open_until_the_prestation_is_contested_or_over()
    {
        Assert.True(Running().AcceptsMessages);
        var p = Completed();
        Assert.True(p.AcceptsMessages);
        p.Dispute(_clock, Party.Client, "Fuite toujours là");
        Assert.False(p.AcceptsMessages);
        var validated = Completed();
        validated.Validate(_clock, Party.Client);
        Assert.False(validated.AcceptsMessages);
        var revoked = Running();
        revoked.Revoke(_clock, Party.Client, "Empêchement");
        Assert.False(revoked.AcceptsMessages);
    }

    [Fact]
    public void A_message_is_trimmed_and_has_1_to_1000_characters()
    {
        Assert.Equal("Bonjour", new Message(_clock, Guid.NewGuid(), Guid.NewGuid(), "  Bonjour ").Text);
        string FieldCode(string? text) =>
            Assert.Throws<DomainException>(() => new Message(_clock, Guid.NewGuid(), Guid.NewGuid(), text)).FieldErrors.Single().Code;
        Assert.Equal("REQUIRED", FieldCode("  "));
        Assert.Equal("REQUIRED", FieldCode(null));
        Assert.Equal("TOO_LONG", FieldCode(new string('a', Message.MaxTextLength + 1)));
    }
}
