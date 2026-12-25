using ServNova.Modules.Catalog.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Domain;

/// <summary>
/// ConditionsFigees (dictionary): what the parties agreed, frozen when the prestation is born and never changed,
/// even if the offer changes. Amounts are integers in the smallest unit of <see cref="Currency"/>.
/// </summary>
public sealed record FrozenTerms(
    string Description,
    long Price,
    string Currency,
    long? Deposit,
    string? Delay,
    DateTimeOffset? StartsAt,
    Modality Modality,
    string? Place,
    HandoverMode? HandoverMode,
    long? DeliveryFee,
    decimal CommissionRate,
    Guid? PlaceLocationId = null)
{
    public const int MaxDescriptionLength = 2000;
    public const int MaxDelayLength = 100;
    public const int MaxPlaceLength = 300;

    public Money Total => new(Price, Currency);

    public Money? DepositAmount => Deposit is { } d ? new Money(d, Currency) : null;

    public Money? DeliveryFeeAmount => DeliveryFee is { } f ? new Money(f, Currency) : null;

    /// <summary>The checks of the dictionary (prix ≥ 0, 0 ≤ acompte &lt; prix, lengths), field by field.</summary>
    public void Check()
    {
        if (string.IsNullOrWhiteSpace(Description))
            throw DomainException.Invalid("description", FieldCodes.Required);
        if (Description.Length > MaxDescriptionLength)
            throw DomainException.Invalid("description", FieldCodes.TooLong);
        if (Price < 0)
            throw DomainException.Invalid("price", FieldCodes.OutOfRange);
        if (Deposit is { } d && (d < 0 || d >= Price))
            throw DomainException.Invalid("deposit", FieldCodes.OutOfRange);
        if (Delay is { Length: > MaxDelayLength })
            throw DomainException.Invalid("delay", FieldCodes.TooLong);
        if (Place is { Length: > MaxPlaceLength })
            throw DomainException.Invalid("place", FieldCodes.TooLong);
        if (DeliveryFee is < 0)
            throw DomainException.Invalid("deliveryFee", FieldCodes.OutOfRange);
    }
}

/// <summary>A transition the machine accepted, for the history and the notifications.</summary>
public sealed record Transition(PrestationStatus? From, PrestationStatus To, Party By, string? Reason);

/// <summary>
/// Prestation (dictionary; D56; state machine, section 3). Every status change goes through one of the methods
/// below: each checks the state of departure, the actor and the guard, and raises the version (optimistic
/// concurrency). A transition the machine does not have: 409 INVALID_TRANSITION; a wrong actor: 403 FORBIDDEN.
/// </summary>
public sealed class Prestation : Entity
{
    public const int MaxReferenceLength = 20;
    public const int MaxTitleLength = 120;
    public const int MaxReasonLength = 300;

    private Prestation()
    {
    }

    private readonly List<QuoteLine> _quoteLines = [];

    private Prestation(TimeProvider clock, string reference, PrestationOrigin origin, Guid clientId, Guid providerId, string title, FrozenTerms terms, IEnumerable<QuoteLine>? quote)
        : base(clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        ArgumentNullException.ThrowIfNull(terms);
        if (clientId == providerId)
            throw new DomainException("FORBIDDEN");
        terms.Check();
        _quoteLines.AddRange((quote ?? []).Select(l => l.Copy()));
        QuoteRules.CheckTerms(_quoteLines, terms.Price, terms.Deposit);
        Reference = reference;
        Origin = origin;
        ClientId = clientId;
        ProviderId = providerId;
        Title = title.Length > MaxTitleLength ? title[..MaxTitleLength] : title;
        Terms = terms;
    }

    /// <summary>Voie A: born from an accepted order, waiting for the client to validate the terms.</summary>
    public static Prestation FromOrder(TimeProvider clock, string reference, Guid orderId, Guid clientId, Guid providerId, string title, FrozenTerms terms, IEnumerable<QuoteLine>? quote = null)
    {
        var prestation = new Prestation(clock, reference, PrestationOrigin.Commande, clientId, providerId, title, terms, quote)
        {
            OrderId = orderId,
            Status = PrestationStatus.EnAttenteDeValidation,
        };
        return prestation;
    }

    /// <summary>Voie B: born from the proposal the client selected; the proposal is the agreement, so it is scheduled at once.</summary>
    public static Prestation FromProposal(TimeProvider clock, string reference, Guid proposalId, Guid clientId, Guid providerId, string title, FrozenTerms terms, Guid? slotId, IEnumerable<QuoteLine>? quote = null)
    {
        var prestation = new Prestation(clock, reference, PrestationOrigin.Proposition, clientId, providerId, title, terms, quote)
        {
            ProposalId = proposalId,
            Status = PrestationStatus.Planifiee,
            SlotId = slotId,
        };
        return prestation;
    }

    public string Reference { get; private set; } = null!;

    public PrestationOrigin Origin { get; private set; }

    public Guid? OrderId { get; private set; }

    public Guid? ProposalId { get; private set; }

    public Guid ClientId { get; private set; }

    public Guid ProviderId { get; private set; }

    /// <summary>The reserved slot, if the start falls in one of the provider's slots (D72).</summary>
    public Guid? SlotId { get; private set; }

    /// <summary>Title of the offer (voie A) or of the request (voie B), frozen at the agreement.</summary>
    public string Title { get; private set; } = null!;

    public FrozenTerms Terms { get; private set; } = null!;

    /// <summary>The tools and materials detailed with the terms (D91), frozen like them; empty when nothing was detailed.</summary>
    public IReadOnlyList<QuoteLine> QuoteLines => _quoteLines;

    public PrestationStatus Status { get; private set; }

    /// <summary>Completed + fenetreContestation: the automatic validation (dictionary « dateLimiteValidation »).</summary>
    public DateTimeOffset? ValidationDeadline { get; private set; }

    public int Version { get; private set; }

    /// <summary>When the provider invited the client to order again after a revocation (D75); once per prestation.</summary>
    public DateTimeOffset? ResumeProposedAt { get; private set; }

    public bool IsFinal => Status is PrestationStatus.Validee or PrestationStatus.Revoquee;

    /// <summary>The party <paramref name="userId"/> plays, or null for a stranger.</summary>
    public Party? PartyOf(Guid userId) =>
        userId == ClientId ? Party.Client : userId == ProviderId ? Party.Provider : null;

    /// <summary>EnAttenteDeValidation to Planifiee: the client accepts the terms (EP-118).</summary>
    public Transition AcceptTerms(TimeProvider clock, Party by, Guid? slotId)
    {
        Expect(PrestationStatus.EnAttenteDeValidation, by, Party.Client);
        SlotId = slotId;
        return Move(clock, PrestationStatus.Planifiee, by, null);
    }

    /// <summary>EnAttenteDeValidation to Revoquee: the client refuses the terms (EP-119), with a reason.</summary>
    public Transition RefuseTerms(TimeProvider clock, Party by, string? reason)
    {
        Expect(PrestationStatus.EnAttenteDeValidation, by, Party.Client);
        return Move(clock, PrestationStatus.Revoquee, by, RequireReason(reason));
    }

    /// <summary>EnAttenteDeValidation to Revoquee by the platform: the terms were not validated in time.</summary>
    public Transition ExpireTerms(TimeProvider clock, DateTimeOffset deadline)
    {
        Expect(PrestationStatus.EnAttenteDeValidation, Party.System, Party.System);
        if (clock.GetUtcNow() < deadline)
            throw new DomainException("INVALID_TRANSITION");
        return Move(clock, PrestationStatus.Revoquee, Party.System, null);
    }

    /// <summary>Planifiee to EnCours (EP-062): the start is reached and the deposit, if any, is confirmed.</summary>
    public Transition Start(TimeProvider clock, Party by, bool depositConfirmed)
    {
        Expect(PrestationStatus.Planifiee, by, Party.Provider);
        if (Terms.StartsAt is { } start && clock.GetUtcNow() < start)
            throw new DomainException("START_NOT_REACHED");
        if (Terms.Deposit is > 0 && !depositConfirmed)
            throw new DomainException("DEPOSIT_NOT_CONFIRMED");
        return Move(clock, PrestationStatus.EnCours, by, null);
    }

    /// <summary>EnCours to Terminee (EP-064): at least one evidence; a sale delivered by ServNova needs a confirmed delivery.</summary>
    public Transition Complete(TimeProvider clock, Party by, bool hasEvidence, bool deliveryConfirmed, TimeSpan disputeWindow)
    {
        Expect(PrestationStatus.EnCours, by, Party.Provider);
        if (!hasEvidence)
            throw new DomainException("EVIDENCE_REQUIRED");
        if (Terms.HandoverMode == HandoverMode.LivraisonPlateforme && !deliveryConfirmed)
            throw new DomainException("DELIVERY_NOT_CONFIRMED");
        var transition = Move(clock, PrestationStatus.Terminee, by, null);
        ValidationDeadline = clock.GetUtcNow() + disputeWindow;
        return transition;
    }

    /// <summary>Terminee to Validee (EP-069): the client validates.</summary>
    public Transition Validate(TimeProvider clock, Party by)
    {
        Expect(PrestationStatus.Terminee, by, Party.Client);
        return Move(clock, PrestationStatus.Validee, by, null);
    }

    /// <summary>
    /// To Contestee (EP-070, D76): during the execution either party; once completed, the client only and before the
    /// end of the dispute window. One dispute per prestation; the automatic validation stops.
    /// </summary>
    public Transition Dispute(TimeProvider clock, Party by, string? reason)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status == PrestationStatus.Contestee)
            throw new DomainException("DISPUTE_ALREADY_OPEN");
        if (by is not (Party.Client or Party.Provider))
            throw new DomainException("FORBIDDEN");
        if (Status == PrestationStatus.Terminee)
        {
            if (by != Party.Client)
                throw new DomainException("FORBIDDEN");
            if (ValidationDeadline is { } deadline && clock.GetUtcNow() >= deadline)
                throw new DomainException("DISPUTE_WINDOW_CLOSED");
        }
        else if (Status != PrestationStatus.EnCours)
        {
            throw new DomainException("INVALID_TRANSITION");
        }

        return Move(clock, PrestationStatus.Contestee, by, RequireReason(reason));
    }

    /// <summary>Terminee to Validee by the system once the dispute window is over (section 7, « Validation automatique »).</summary>
    public Transition AutoValidate(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status != PrestationStatus.Terminee || ValidationDeadline is not { } deadline || clock.GetUtcNow() < deadline)
            throw new DomainException("INVALID_TRANSITION");
        return Move(clock, PrestationStatus.Validee, Party.System, null);
    }

    /// <summary>Contestee to Validee, or to Revoquee when the decision revokes it (EP-077, administrator).</summary>
    public Transition Decide(TimeProvider clock, Party by, bool revoke, string? reason)
    {
        Expect(PrestationStatus.Contestee, by, Party.Admin);
        return Move(clock, revoke ? PrestationStatus.Revoquee : PrestationStatus.Validee, by, RequireReason(reason));
    }

    /// <summary>
    /// Planifiee or EnCours to Revoquee (EP-120, D56): either party, with a reason. A contested prestation is
    /// decided by an administrator only (409 DISPUTE_ALREADY_OPEN).
    /// </summary>
    public Transition Revoke(TimeProvider clock, Party by, string? reason)
    {
        if (by is not (Party.Client or Party.Provider))
            throw new DomainException("FORBIDDEN");
        if (Status == PrestationStatus.Contestee)
            throw new DomainException("DISPUTE_ALREADY_OPEN");
        if (Status is not (PrestationStatus.Planifiee or PrestationStatus.EnCours))
            throw new DomainException("INVALID_TRANSITION");
        return Move(clock, PrestationStatus.Revoquee, by, RequireReason(reason));
    }

    /// <summary>
    /// D75: after a revocation that the provider did not make (the client, or the system), the provider may invite
    /// the client to order again, once. The prestation stays Revoquee: resuming is a new order, linked to this one.
    /// </summary>
    public void ProposeResume(TimeProvider clock, Party by, bool revokedByProvider)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (by != Party.Provider)
            throw new DomainException("FORBIDDEN");
        if (Status != PrestationStatus.Revoquee || Origin != PrestationOrigin.Commande || revokedByProvider)
            throw new DomainException("RESUME_NOT_ALLOWED");
        if (ResumeProposedAt is not null)
            throw new DomainException("RESUME_ALREADY_PROPOSED");
        ResumeProposedAt = clock.GetUtcNow();
        Touch(clock);
    }

    /// <summary>
    /// D89: the parties write to each other until the prestation is contested or over; the conversation then stays
    /// readable but closed, so that it can serve as evidence.
    /// </summary>
    public bool AcceptsMessages => Status is not PrestationStatus.Contestee && !IsFinal;

    /// <summary>
    /// D91: a supplementary quote is sent, answered or withdrawn while the prestation is scheduled or in progress. The
    /// status does not change, but the version does: an answer and a transition sent at once cannot both succeed.
    /// </summary>
    public void RecordQuoteAction(TimeProvider clock, Party by, Party allowed)
    {
        if (by != allowed)
            throw new DomainException("FORBIDDEN");
        if (Status is not (PrestationStatus.Planifiee or PrestationStatus.EnCours))
            throw new DomainException("INVALID_TRANSITION");
        Version++;
        Touch(clock);
    }

    /// <summary>Evidence can be added while the prestation is alive (scheduled, in progress, completed or contested).</summary>
    public void EnsureAcceptsEvidence()
    {
        if (Status is PrestationStatus.EnAttenteDeValidation || IsFinal)
            throw new DomainException("INVALID_TRANSITION");
    }

    private void Expect(PrestationStatus from, Party by, Party allowed)
    {
        if (Status != from)
            throw new DomainException("INVALID_TRANSITION");
        if (by != allowed)
            throw new DomainException("FORBIDDEN");
    }

    private static string RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw DomainException.Invalid("reason", FieldCodes.Required);
        reason = reason.Trim();
        if (reason.Length > MaxReasonLength)
            throw DomainException.Invalid("reason", FieldCodes.TooLong);
        return reason;
    }

    private Transition Move(TimeProvider clock, PrestationStatus to, Party by, string? reason)
    {
        var from = Status;
        Status = to;
        Version++;
        Touch(clock);
        return new Transition(from, to, by, reason);
    }
}

/// <summary>Justificatif (dictionary): a file or a link that a party adds to the prestation (exactly one of the two).</summary>
public sealed class Evidence : Entity
{
    public const int MaxLinkLength = 300;
    public const int MaxDescriptionLength = 300;

    private Evidence()
    {
    }

    public Evidence(TimeProvider clock, Guid prestationId, Guid authorId, EvidenceType type, Guid? fileId, string? link, string? description)
        : base(clock)
    {
        link = string.IsNullOrWhiteSpace(link) ? null : link.Trim();
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (type == EvidenceType.Lien)
        {
            if (link is null)
                throw DomainException.Invalid("url", FieldCodes.Required);
            if (fileId is not null)
                throw DomainException.Invalid("fileId", FieldCodes.NotAllowed);
            if (link.Length > MaxLinkLength)
                throw DomainException.Invalid("url", FieldCodes.TooLong);
            if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw DomainException.Invalid("url");
        }
        else
        {
            if (fileId is null)
                throw DomainException.Invalid("fileId", FieldCodes.Required);
            if (link is not null)
                throw DomainException.Invalid("url", FieldCodes.NotAllowed);
        }

        if (description is { Length: > MaxDescriptionLength })
            throw DomainException.Invalid("description", FieldCodes.TooLong);
        PrestationId = prestationId;
        AuthorId = authorId;
        Type = type;
        FileId = fileId;
        Link = link;
        Description = description;
    }

    public Guid PrestationId { get; private set; }

    public Guid AuthorId { get; private set; }

    public EvidenceType Type { get; private set; }

    public Guid? FileId { get; private set; }

    public string? Link { get; private set; }

    public string? Description { get; private set; }
}
