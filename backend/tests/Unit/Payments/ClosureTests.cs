using ServNova.Modules.Payments.Domain;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Payments;

/// <summary>Disputes, their pieces and the reviews (D76), without a database.</summary>
public sealed class ClosureTests
{
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero));
    private readonly Guid _client = Guid.NewGuid();
    private readonly Guid _provider = Guid.NewGuid();

    private Dispute Open() => new(_clock, Guid.NewGuid(), _client, _provider, DisputeReason.NonConforme, "  La fuite continue.  ");

    private static string CodeOf(Action action) => Assert.Throws<DomainException>(action).Code;

    [Fact]
    public void A_dispute_is_taken_then_decided_by_the_same_administrator_with_a_reason()
    {
        var d = Open();
        Assert.Equal("La fuite continue.", d.Description);
        Assert.True(d.IsParty(_provider));
        var admin = Guid.NewGuid();
        Assert.Equal("DISPUTE_NOT_IN_PROGRESS", CodeOf(() => d.Decide(_clock, admin, DisputeDecision.Avertissement, "x")));
        d.Take(_clock, admin);
        Assert.Equal("DISPUTE_ALREADY_TAKEN", CodeOf(() => d.Take(_clock, Guid.NewGuid())));
        Assert.Equal("FORBIDDEN", CodeOf(() => d.Decide(_clock, Guid.NewGuid(), DisputeDecision.Avertissement, "x")));
        Assert.Equal("REQUIRED", Assert.Throws<DomainException>(() => d.Decide(_clock, admin, DisputeDecision.Avertissement, " ")).FieldErrors.Single().Code);
        var t = d.Decide(_clock, admin, DisputeDecision.ClasseSansSuite, "Travail conforme aux photos.");
        Assert.Equal((DisputeStatus.EnTraitement, DisputeStatus.Resolu), t);
        Assert.Equal(_clock.GetUtcNow(), d.DecidedAt);
        Assert.Equal("DISPUTE_CLOSED", CodeOf(d.EnsureOpen));
        Assert.Equal("DISPUTE_CLOSED", CodeOf(() => d.Take(_clock, admin)));
    }

    [Fact]
    public void A_party_cannot_contest_against_themselves_nor_without_a_description()
    {
        Assert.Equal("FORBIDDEN", CodeOf(() => _ = new Dispute(_clock, Guid.NewGuid(), _client, _client, DisputeReason.Autre, "x")));
        Assert.Throws<DomainException>(() => new Dispute(_clock, Guid.NewGuid(), _client, _provider, DisputeReason.Autre, ""));
    }

    [Fact]
    public void A_piece_is_a_file_or_an_https_link_never_both()
    {
        var id = Guid.NewGuid();
        Assert.NotNull(new DisputeEvidence(_clock, id, _client, Guid.NewGuid(), null, null).FileId);
        Assert.Equal("https://exemple.cg/v", new DisputeEvidence(_clock, id, _client, null, " https://exemple.cg/v ", "vidéo").Link);
        Assert.Throws<DomainException>(() => new DisputeEvidence(_clock, id, _client, null, null, null));
        Assert.Throws<DomainException>(() => new DisputeEvidence(_clock, id, _client, Guid.NewGuid(), "https://exemple.cg", null));
        Assert.Throws<DomainException>(() => new DisputeEvidence(_clock, id, _client, null, "http://exemple.cg", null));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void A_rating_is_between_one_and_five(int rating) =>
        Assert.Equal("OUT_OF_RANGE", Assert.Throws<DomainException>(() => new Review(_clock, Guid.NewGuid(), _client, _provider, rating, null)).FieldErrors.Single().Code);

    [Fact]
    public void A_review_is_published_and_can_be_masked()
    {
        var r = new Review(_clock, Guid.NewGuid(), _client, _provider, 5, "   ");
        Assert.Null(r.Comment);
        Assert.Equal(ReviewStatus.Publiee, r.Status);
        r.Mask(_clock);
        Assert.Equal(ReviewStatus.Masquee, r.Status);
        Assert.Equal("FORBIDDEN", CodeOf(() => _ = new Review(_clock, Guid.NewGuid(), _client, _client, 4, null)));
    }
}
