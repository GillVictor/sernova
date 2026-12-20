using System.Text.RegularExpressions;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Transactions;

/// <summary>The prestation machine (docs/transaction-state-machine.md, section 2), without a database.</summary>
public sealed class PrestationTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
    private readonly ManualTimeProvider _clock = new(Start);

    private Prestation New(long? deposit = null, HandoverMode? handover = null) =>
        Prestation.FromOrder(_clock, "SN-2026-000001", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Réparation de fuite",
            new FrozenTerms("Joint et siphon.", 15000, "XAF", deposit, "2 h", Start.AddDays(1), Modality.ADomicile, null, handover, null, 5));

    private static string CodeOf(Action action) => Assert.Throws<DomainException>(action).Code;

    [Fact]
    public void It_goes_through_the_nominal_path_and_counts_its_versions()
    {
        var p = New();
        Assert.Equal(PrestationStatus.EnAttenteDeValidation, p.Status);
        var slot = Guid.NewGuid();
        Assert.Equal(PrestationStatus.Planifiee, p.AcceptTerms(_clock, Party.Client, slot).To);
        Assert.Equal(slot, p.SlotId);
        _clock.Advance(TimeSpan.FromDays(1));
        p.Start(_clock, Party.Provider, depositConfirmed: false);
        p.Complete(_clock, Party.Provider, hasEvidence: true, deliveryConfirmed: false, TimeSpan.FromHours(72));
        Assert.Equal(_clock.GetUtcNow().AddHours(72), p.ValidationDeadline);
        var last = p.Validate(_clock, Party.Client);
        Assert.Equal((PrestationStatus.Terminee, PrestationStatus.Validee), (last.From, last.To));
        Assert.True(p.IsFinal);
        Assert.Equal(4, p.Version);
    }

    [Fact]
    public void Each_transition_belongs_to_one_party()
    {
        var p = New();
        Assert.Equal("FORBIDDEN", CodeOf(() => p.AcceptTerms(_clock, Party.Provider, null)));
        p.AcceptTerms(_clock, Party.Client, null);
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal("FORBIDDEN", CodeOf(() => p.Start(_clock, Party.Client, false)));
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => p.Validate(_clock, Party.Client)));
    }

    [Fact]
    public void The_start_waits_for_the_date_and_the_agreed_deposit()
    {
        var p = New(deposit: 5000);
        p.AcceptTerms(_clock, Party.Client, null);
        Assert.Equal("START_NOT_REACHED", CodeOf(() => p.Start(_clock, Party.Provider, depositConfirmed: true)));
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal("DEPOSIT_NOT_CONFIRMED", CodeOf(() => p.Start(_clock, Party.Provider, depositConfirmed: false)));
        Assert.Equal(PrestationStatus.EnCours, p.Start(_clock, Party.Provider, depositConfirmed: true).To);
    }

    [Fact]
    public void Completing_needs_evidence_and_a_platform_delivery_needs_its_confirmation()
    {
        var p = New(handover: HandoverMode.LivraisonPlateforme);
        p.AcceptTerms(_clock, Party.Client, null);
        _clock.Advance(TimeSpan.FromDays(1));
        p.Start(_clock, Party.Provider, false);
        Assert.Equal("EVIDENCE_REQUIRED", CodeOf(() => p.Complete(_clock, Party.Provider, false, true, TimeSpan.FromHours(72))));
        Assert.Equal("DELIVERY_NOT_CONFIRMED", CodeOf(() => p.Complete(_clock, Party.Provider, true, false, TimeSpan.FromHours(72))));
    }

    [Fact]
    public void Refusing_or_revoking_needs_a_reason_and_ends_the_prestation()
    {
        var p = New();
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => p.RefuseTerms(_clock, Party.Client, "  ")));
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => p.Revoke(_clock, Party.Client, "Trop tard.")));
        p.AcceptTerms(_clock, Party.Client, null);
        var revoked = p.Revoke(_clock, Party.Provider, "Empêchement.");
        Assert.Equal((PrestationStatus.Revoquee, "Empêchement."), (revoked.To, revoked.Reason));
        Assert.Equal("INVALID_TRANSITION", CodeOf(p.EnsureAcceptsEvidence));
    }

    [Fact]
    public void Only_the_provider_proposes_to_resume_once_a_revocation_they_did_not_make()
    {
        var p = New();
        Assert.Equal("RESUME_NOT_ALLOWED", CodeOf(() => p.ProposeResume(_clock, Party.Provider, revokedByProvider: false)));
        p.AcceptTerms(_clock, Party.Client, null);
        p.Revoke(_clock, Party.Client, "Empêchement.");
        Assert.Equal("FORBIDDEN", CodeOf(() => p.ProposeResume(_clock, Party.Client, revokedByProvider: false)));
        Assert.Equal("RESUME_NOT_ALLOWED", CodeOf(() => p.ProposeResume(_clock, Party.Provider, revokedByProvider: true)));
        p.ProposeResume(_clock, Party.Provider, revokedByProvider: false);
        Assert.Equal((PrestationStatus.Revoquee, Start), (p.Status, p.ResumeProposedAt!.Value));
        Assert.Equal("RESUME_ALREADY_PROPOSED", CodeOf(() => p.ProposeResume(_clock, Party.Provider, revokedByProvider: false)));
    }

    [Fact]
    public void The_terms_expire_only_after_their_deadline()
    {
        var p = New();
        var deadline = Start.AddHours(48);
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => p.ExpireTerms(_clock, deadline)));
        _clock.Advance(TimeSpan.FromHours(48));
        Assert.Equal(PrestationStatus.Revoquee, p.ExpireTerms(_clock, deadline).To);
    }

    [Fact]
    public void Every_notification_text_renders_without_a_missing_placeholder()
    {
        var values = new Dictionary<string, string> { ["reference"] = "SN-2026-000001", ["title"] = "Fuite", ["reason"] = "Motif", ["hours"] = "48", ["amount"] = "8 000 FCFA", ["cause"] = "solde insuffisant", ["rating"] = "4", ["fee"] = "1 500 FCFA", ["type"] = "identité", ["level"] = "N2" };
        Assert.NotEmpty(NotificationTexts.Keys());
        foreach (var key in NotificationTexts.Keys())
            Assert.DoesNotMatch(new Regex(@"\{\w+\}"), NotificationTexts.Render(key, "fr", values));
        Assert.Equal(NotificationTexts.Render("order.accepted", "fr", values), NotificationTexts.Render("order.accepted", "ln", values));
    }
}
