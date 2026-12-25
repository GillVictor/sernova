using ServNova.Modules.Transactions.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Matching.Domain;

#pragma warning disable CA1707
/// <summary>StatutDemande (dictionary; state machine, section 2).</summary>
public enum RequestStatus { Ouverte, Attribuee, Expiree, Fermee }

/// <summary>StatutProposition (dictionary): only « Active » counts in the cap.</summary>
public enum ProposalStatus { Active, Retenue, NonRetenue, Retiree }

/// <summary>LieuRealisation (D87): where the client expects the work, for information only (the geographic filter
/// is the location).</summary>
public enum RequestPlace { ADistance, EnPresentiel }
#pragma warning restore CA1707

/// <summary>
/// Demande (dictionary; voie B): a client describes a need for one service; the eligible providers answer with a
/// private proposal until the request expires (dureeDemande). The cap of active proposals (maxPropositions, copied
/// at publication) is counted here, so that two proposals sent at once meet the version of the request.
/// </summary>
public sealed class ServiceRequest : Entity
{
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 2000;

    private ServiceRequest()
    {
    }

    public ServiceRequest(
        TimeProvider clock, Guid clientId, Guid categoryId, Guid? locationId, string title, string description, DateOnly? deadline,
        long? budget, string currency, DateTimeOffset expiresAt, int maxProposals, int recipientCount, RequestPlace? place = null)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        title = (title ?? string.Empty).Trim();
        description = (description ?? string.Empty).Trim();
        if (title.Length == 0)
            throw DomainException.Invalid("title", FieldCodes.Required);
        if (title.Length > MaxTitleLength)
            throw DomainException.Invalid("title", FieldCodes.TooLong);
        if (description.Length == 0)
            throw DomainException.Invalid("description", FieldCodes.Required);
        if (description.Length > MaxDescriptionLength)
            throw DomainException.Invalid("description", FieldCodes.TooLong);
        if (budget is <= 0)
            throw DomainException.Invalid("budget", FieldCodes.OutOfRange);
        if (deadline is { } d && d < DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            throw DomainException.Invalid("deadline", FieldCodes.OutOfRange);
        if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3)
            throw DomainException.Invalid("currency");
        if (expiresAt <= clock.GetUtcNow() || maxProposals <= 0 || recipientCount < 0)
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        ClientId = clientId;
        CategoryId = categoryId;
        LocationId = locationId;
        Place = place;
        Title = title;
        Description = description;
        Deadline = deadline;
        Budget = budget;
        Currency = currency.ToUpperInvariant();
        ExpiresAt = expiresAt;
        MaxProposals = maxProposals;
        RecipientCount = recipientCount;
        Status = RequestStatus.Ouverte;
    }

    public Guid ClientId { get; private set; }

    /// <summary>The service (active leaf category): only its providers see the request.</summary>
    public Guid CategoryId { get; private set; }

    /// <summary>Where the need is; none for a remote need (no geographic filter).</summary>
    public Guid? LocationId { get; private set; }

    /// <summary>Remote or in person, as the client indicates it (D87); none when not said. It filters nothing.</summary>
    public RequestPlace? Place { get; private set; }

    public string Title { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    public DateOnly? Deadline { get; private set; }

    /// <summary>Indicative budget, smallest unit of <see cref="Currency"/>.</summary>
    public long? Budget { get; private set; }

    public string Currency { get; private set; } = null!;

    public RequestStatus Status { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Providers told at publication (a snapshot, D07).</summary>
    public int RecipientCount { get; private set; }

    public int MaxProposals { get; private set; }

    public int ActiveProposals { get; private set; }

    public int Version { get; private set; }

    public bool IsOpen(DateTimeOffset now) => Status == RequestStatus.Ouverte && now < ExpiresAt;

    public void EnsureOpen(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (!IsOpen(clock.GetUtcNow()))
            throw new DomainException("REQUEST_NOT_OPEN");
    }

    /// <summary>A new active proposal takes a place (PROPOSAL_CAP_REACHED when none is left).</summary>
    public void TakePlace(TimeProvider clock)
    {
        EnsureOpen(clock);
        if (ActiveProposals >= MaxProposals)
            throw new DomainException("PROPOSAL_CAP_REACHED");
        ActiveProposals++;
        Bump(clock);
    }

    /// <summary>A withdrawn or refused proposal frees its place.</summary>
    public void FreePlace(TimeProvider clock)
    {
        ActiveProposals = Math.Max(0, ActiveProposals - 1);
        Bump(clock);
    }

    /// <summary>EP-041: more time to receive proposals, never beyond the creation plus twice dureeDemande.</summary>
    public void Extend(TimeProvider clock, int hours, int maxHours)
    {
        EnsureOpen(clock);
        if (hours < 1 || hours > maxHours)
            throw DomainException.Invalid("hours", FieldCodes.OutOfRange);
        var limit = CreatedAt + TimeSpan.FromHours(2 * maxHours);
        var next = ExpiresAt + TimeSpan.FromHours(hours);
        ExpiresAt = next > limit ? limit : next;
        Bump(clock);
    }

    /// <summary>EP-042: the client closes the request; the active proposals are not selected.</summary>
    public void Close(TimeProvider clock)
    {
        EnsureOpen(clock);
        Status = RequestStatus.Fermee;
        ActiveProposals = 0;
        Bump(clock);
    }

    /// <summary>EP-050: a proposal is selected; the request is assigned.</summary>
    public void Assign(TimeProvider clock)
    {
        EnsureOpen(clock);
        Status = RequestStatus.Attribuee;
        ActiveProposals = 0;
        Bump(clock);
    }

    /// <summary>Scheduled task: an open request past its date expires.</summary>
    public bool Expire(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status != RequestStatus.Ouverte || clock.GetUtcNow() < ExpiresAt)
            return false;
        Status = RequestStatus.Expiree;
        ActiveProposals = 0;
        Bump(clock);
        return true;
    }

    /// <summary>The prestation was revoked before it started: the request opens again if its date is not past.</summary>
    public bool Reopen(TimeProvider clock, int activeProposals)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status != RequestStatus.Attribuee || clock.GetUtcNow() >= ExpiresAt)
            return false;
        Status = RequestStatus.Ouverte;
        ActiveProposals = activeProposals;
        Bump(clock);
        return true;
    }

    private void Bump(TimeProvider clock)
    {
        Version++;
        Touch(clock);
    }
}

/// <summary>
/// Proposition (dictionary; state machine, section 2): a provider's private answer to a request. Its terms become
/// the frozen terms of the prestation once the client selects it (the proposal is the agreement).
/// </summary>
public sealed class Proposal : Entity
{
    public const int MaxConditionsLength = 1000;
    public const int MaxDelayLength = 100;
    public const int MaxReasonLength = 300;

    private readonly List<QuoteLine> _quoteLines = [];

    private Proposal()
    {
    }

    public Proposal(TimeProvider clock, Guid requestId, Guid providerId, string currency, ProposalTerms terms)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(terms);
        RequestId = requestId;
        ProviderId = providerId;
        Currency = currency;
        Status = ProposalStatus.Active;
        Apply(clock, terms);
    }

    public Guid RequestId { get; private set; }

    public Guid ProviderId { get; private set; }

    public long Price { get; private set; }

    /// <summary>Arrangement « acompte + solde » when set; otherwise one payment at the validation.</summary>
    public long? Deposit { get; private set; }

    public string Currency { get; private set; } = null!;

    public string? Delay { get; private set; }

    public DateTimeOffset? StartsAt { get; private set; }

    public string? Conditions { get; private set; }

    /// <summary>The tools and materials to buy, included in the price (D91); empty when nothing is detailed.</summary>
    public IReadOnlyList<QuoteLine> QuoteLines => _quoteLines;

    public ProposalStatus Status { get; private set; }

    /// <summary>Why it was not selected (client's refusal, closing, expiry).</summary>
    public string? Reason { get; private set; }

    /// <summary>Not selected only because another one was: active again if the request reopens.</summary>
    public bool SetAsideBySelection { get; private set; }

    public int Version { get; private set; }

    /// <summary>EP-045: the author changes an active proposal.</summary>
    public void Update(TimeProvider clock, ProposalTerms terms)
    {
        EnsureActive();
        Apply(clock, terms);
    }

    public void Withdraw(TimeProvider clock) => Move(clock, ProposalStatus.Retiree, null);

    public void Reject(TimeProvider clock, string? reason)
    {
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason is { Length: > MaxReasonLength })
            throw DomainException.Invalid("reason", FieldCodes.TooLong);
        Move(clock, ProposalStatus.NonRetenue, reason);
    }

    public void Select(TimeProvider clock) => Move(clock, ProposalStatus.Retenue, null);

    /// <summary>System: another proposal was selected, the request closed or expired.</summary>
    public void SetAside(TimeProvider clock, bool bySelection)
    {
        Move(clock, ProposalStatus.NonRetenue, null);
        SetAsideBySelection = bySelection;
    }

    /// <summary>System: the request reopened; a proposal set aside by the selection is active again.</summary>
    public bool Reactivate(TimeProvider clock)
    {
        if (Status != ProposalStatus.NonRetenue || !SetAsideBySelection)
            return false;
        Status = ProposalStatus.Active;
        SetAsideBySelection = false;
        Version++;
        Touch(clock);
        return true;
    }

    /// <summary>The selected proposal whose prestation was revoked before it started.</summary>
    public void Drop(TimeProvider clock)
    {
        if (Status != ProposalStatus.Retenue)
            throw new DomainException("PROPOSAL_NOT_ACTIVE");
        Status = ProposalStatus.NonRetenue;
        Version++;
        Touch(clock);
    }

    public void EnsureActive()
    {
        if (Status != ProposalStatus.Active)
            throw new DomainException("PROPOSAL_NOT_ACTIVE");
    }

    private void Move(TimeProvider clock, ProposalStatus to, string? reason)
    {
        EnsureActive();
        Status = to;
        Reason = reason;
        Version++;
        Touch(clock);
    }

    private void Apply(TimeProvider clock, ProposalTerms terms)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (terms.Price <= 0)
            throw DomainException.Invalid("price", FieldCodes.OutOfRange);
        if (terms.Deposit is { } d && (d <= 0 || d >= terms.Price))
            throw DomainException.Invalid("deposit", FieldCodes.OutOfRange);
        var delay = string.IsNullOrWhiteSpace(terms.Delay) ? null : terms.Delay.Trim();
        var conditions = string.IsNullOrWhiteSpace(terms.Conditions) ? null : terms.Conditions.Trim();
        if (delay is { Length: > MaxDelayLength })
            throw DomainException.Invalid("delay", FieldCodes.TooLong);
        if (conditions is { Length: > MaxConditionsLength })
            throw DomainException.Invalid("conditions", FieldCodes.TooLong);
        if (terms.StartsAt is { } s && s <= clock.GetUtcNow())
            throw DomainException.Invalid("startDate", FieldCodes.OutOfRange);
        var quote = terms.Quote ?? [];
        QuoteRules.CheckTerms(quote, terms.Price, terms.Deposit);
        if (!ReferenceEquals(quote, _quoteLines))
        {
            _quoteLines.Clear();
            _quoteLines.AddRange(quote);
        }

        Price = terms.Price;
        Deposit = terms.Deposit;
        Delay = delay;
        Conditions = conditions;
        StartsAt = terms.StartsAt;
        Version++;
        Touch(clock);
    }
}

/// <summary>What a provider proposes (EP-044, EP-045), amounts in the request's currency.</summary>
public sealed record ProposalTerms(
    long Price, long? Deposit, string? Delay, DateTimeOffset? StartsAt, string? Conditions, IReadOnlyList<QuoteLine>? Quote = null);
