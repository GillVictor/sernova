using ServNova.Modules.Matching.Domain;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Matching;

/// <summary>Requests and private proposals of voie B (state machine, section 2; D77), without a database.</summary>
public sealed class RequestTests
{
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero));

    private ServiceRequest Open(int cap = 2) => new(
        _clock, Guid.NewGuid(), Guid.NewGuid(), null, "Fuite sous l'évier", "L'eau coule.", null, 20000, "xaf",
        _clock.GetUtcNow().AddHours(72), cap, 3);

    private Proposal Propose(long price = 18000, long? deposit = null) =>
        new(_clock, Guid.NewGuid(), Guid.NewGuid(), "XAF", new ProposalTerms(price, deposit, " Demain ", null, "  "));

    private static string CodeOf(Action action) => Assert.Throws<DomainException>(action).Code;

    [Fact]
    public void A_request_counts_its_active_proposals_up_to_its_cap()
    {
        var request = Open(cap: 2);
        Assert.Equal("XAF", request.Currency);
        request.TakePlace(_clock);
        request.TakePlace(_clock);
        Assert.Equal("PROPOSAL_CAP_REACHED", CodeOf(() => request.TakePlace(_clock)));
        request.FreePlace(_clock);
        request.TakePlace(_clock);
        Assert.Equal(2, request.ActiveProposals);
    }

    [Fact]
    public void An_extension_is_bounded_and_an_expired_request_refuses_everything()
    {
        var request = Open();
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => request.Extend(_clock, 0, 72)));
        request.Extend(_clock, 72, 72);
        request.Extend(_clock, 72, 72); // capped at the creation plus twice the duration
        Assert.Equal(_clock.GetUtcNow().AddHours(144), request.ExpiresAt);

        Assert.False(request.Expire(_clock));
        _clock.Advance(TimeSpan.FromHours(144));
        Assert.True(request.Expire(_clock));
        Assert.Equal(RequestStatus.Expiree, request.Status);
        Assert.Equal("REQUEST_NOT_OPEN", CodeOf(() => request.TakePlace(_clock)));
        Assert.Equal("REQUEST_NOT_OPEN", CodeOf(() => request.Close(_clock)));
        Assert.False(request.Reopen(_clock, 1));
    }

    [Fact]
    public void An_assigned_request_reopens_only_before_its_date()
    {
        var request = Open();
        request.TakePlace(_clock);
        request.Assign(_clock);
        Assert.Equal(RequestStatus.Attribuee, request.Status);
        Assert.Equal("REQUEST_NOT_OPEN", CodeOf(() => request.Assign(_clock)));
        Assert.True(request.Reopen(_clock, 1));
        Assert.Equal(RequestStatus.Ouverte, request.Status);
        Assert.Equal(1, request.ActiveProposals);

        request.Assign(_clock);
        _clock.Advance(TimeSpan.FromHours(73));
        Assert.False(request.Reopen(_clock, 1));
    }

    [Fact]
    public void A_request_needs_a_title_a_description_and_a_positive_budget()
    {
        var field = Assert.Throws<DomainException>(() => new ServiceRequest(
            _clock, Guid.NewGuid(), Guid.NewGuid(), null, " ", "x", null, null, "XAF", _clock.GetUtcNow().AddHours(1), 1, 0));
        Assert.Equal("VALIDATION_FAILED", field.Code);
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => _ = new ServiceRequest(
            _clock, Guid.NewGuid(), Guid.NewGuid(), null, "Titre", "x", null, 0, "XAF", _clock.GetUtcNow().AddHours(1), 1, 0)));
    }

    [Fact]
    public void A_proposal_keeps_a_deposit_below_its_price_and_a_start_in_the_future()
    {
        var proposal = Propose(18000, 5000);
        Assert.Equal("Demain", proposal.Delay);
        Assert.Null(proposal.Conditions);
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => proposal.Update(_clock, new ProposalTerms(18000, 18000, null, null, null))));
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => proposal.Update(_clock, new ProposalTerms(0, null, null, null, null))));
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => proposal.Update(_clock, new ProposalTerms(18000, null, null, _clock.GetUtcNow(), null))));
        proposal.Update(_clock, new ProposalTerms(16000, null, null, _clock.GetUtcNow().AddDays(1), "Joint compris"));
        Assert.Equal(16000, proposal.Price);
        Assert.Null(proposal.Deposit);
    }

    [Fact]
    public void Only_an_active_proposal_moves_and_only_one_set_aside_by_the_selection_comes_back()
    {
        var withdrawn = Propose();
        withdrawn.Withdraw(_clock);
        Assert.Equal(ProposalStatus.Retiree, withdrawn.Status);
        Assert.Equal("PROPOSAL_NOT_ACTIVE", CodeOf(() => withdrawn.Select(_clock)));

        var rejected = Propose();
        rejected.Reject(_clock, "  Trop cher ");
        Assert.Equal("Trop cher", rejected.Reason);
        Assert.False(rejected.Reactivate(_clock));

        var other = Propose();
        other.SetAside(_clock, bySelection: true);
        Assert.True(other.Reactivate(_clock));
        Assert.Equal(ProposalStatus.Active, other.Status);

        var selected = Propose();
        selected.Select(_clock);
        Assert.Equal("PROPOSAL_NOT_ACTIVE", CodeOf(() => selected.Withdraw(_clock)));
        selected.Drop(_clock);
        Assert.Equal(ProposalStatus.NonRetenue, selected.Status);
        Assert.Equal("PROPOSAL_NOT_ACTIVE", CodeOf(() => selected.Drop(_clock)));
    }
}
