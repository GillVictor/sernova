using ServNova.SharedKernel;

namespace ServNova.Modules.Payments.Domain;

#pragma warning disable CA1707
/// <summary>MotifLitige (dictionary; mockup D27).</summary>
public enum DisputeReason { NonConforme, Incomplet, Retard, Autre }

/// <summary>StatutLitige (dictionary).</summary>
public enum DisputeStatus { Ouvert, EnTraitement, Resolu }

/// <summary>DecisionLitige (dictionary; mockup D32). Only « RevocationPrestation » revokes the prestation; any other validates it.</summary>
public enum DisputeDecision { ClasseSansSuite, Avertissement, CorrectionAvis, Suspension, RevocationPrestation }

/// <summary>StatutEvaluation (dictionary).</summary>
public enum ReviewStatus { Publiee, Signalee, Masquee }
#pragma warning restore CA1707

/// <summary>
/// Litige (dictionary; D76). One per prestation, opened by a party against the other; an administrator with
/// disputes.resolve takes it, then decides with a reason. The platform holds no funds (D53): a decision never refunds.
/// </summary>
public sealed class Dispute : Entity
{
    public const int MaxDescriptionLength = 2000;
    public const int MaxDecisionReasonLength = 1000;

    private Dispute()
    {
    }

    public Dispute(TimeProvider clock, Guid prestationId, Guid openedBy, Guid targetId, DisputeReason reason, string description)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        description = (description ?? string.Empty).Trim();
        if (description.Length == 0)
            throw DomainException.Invalid("description", FieldCodes.Required);
        if (description.Length > MaxDescriptionLength)
            throw DomainException.Invalid("description", FieldCodes.TooLong);
        if (openedBy == targetId)
            throw new DomainException("FORBIDDEN");
        PrestationId = prestationId;
        OpenedBy = openedBy;
        TargetId = targetId;
        Reason = reason;
        Description = description;
        Status = DisputeStatus.Ouvert;
        OpenedAt = clock.GetUtcNow();
    }

    public Guid PrestationId { get; private set; }

    public Guid OpenedBy { get; private set; }

    /// <summary>« partieVisee »: the other party.</summary>
    public Guid TargetId { get; private set; }

    public Guid? HandledBy { get; private set; }

    public DisputeReason Reason { get; private set; }

    public string Description { get; private set; } = null!;

    public DisputeStatus Status { get; private set; }

    public DisputeDecision? Decision { get; private set; }

    public string? DecisionReason { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public int Version { get; private set; }

    public bool IsParty(Guid userId) => userId == OpenedBy || userId == TargetId;

    /// <summary>EP-075: Ouvert to EnTraitement (DISPUTE_ALREADY_TAKEN otherwise).</summary>
    public (DisputeStatus From, DisputeStatus To) Take(TimeProvider clock, Guid adminId)
    {
        if (Status != DisputeStatus.Ouvert)
            throw new DomainException(Status == DisputeStatus.Resolu ? "DISPUTE_CLOSED" : "DISPUTE_ALREADY_TAKEN");
        HandledBy = adminId;
        return Move(clock, DisputeStatus.EnTraitement);
    }

    /// <summary>EP-077: EnTraitement to Resolu, by the administrator who took it, with a reason.</summary>
    public (DisputeStatus From, DisputeStatus To) Decide(TimeProvider clock, Guid adminId, DisputeDecision decision, string? reason)
    {
        if (Status != DisputeStatus.EnTraitement)
            throw new DomainException("DISPUTE_NOT_IN_PROGRESS");
        if (HandledBy != adminId)
            throw new DomainException("FORBIDDEN");
        reason = (reason ?? string.Empty).Trim();
        if (reason.Length == 0)
            throw DomainException.Invalid("reason", FieldCodes.Required);
        if (reason.Length > MaxDecisionReasonLength)
            throw DomainException.Invalid("reason", FieldCodes.TooLong);
        Decision = decision;
        DecisionReason = reason;
        DecidedAt = clock.GetUtcNow();
        return Move(clock, DisputeStatus.Resolu);
    }

    /// <summary>Evidence can be added until the decision (DISPUTE_CLOSED).</summary>
    public void EnsureOpen()
    {
        if (Status == DisputeStatus.Resolu)
            throw new DomainException("DISPUTE_CLOSED");
    }

    private (DisputeStatus From, DisputeStatus To) Move(TimeProvider clock, DisputeStatus to)
    {
        var from = Status;
        Status = to;
        Version++;
        Touch(clock);
        return (from, to);
    }
}

/// <summary>A piece of a dispute (EP-070, EP-071): a file of its author (purpose PieceLitige) or an https link.</summary>
public sealed class DisputeEvidence : Entity
{
    public const int MaxLinkLength = 300;
    public const int MaxDescriptionLength = 300;

    private DisputeEvidence()
    {
    }

    public DisputeEvidence(TimeProvider clock, Guid disputeId, Guid authorId, Guid? fileId, string? link, string? description)
        : base(clock)
    {
        link = string.IsNullOrWhiteSpace(link) ? null : link.Trim();
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if ((fileId is null) == (link is null))
            throw DomainException.Invalid(fileId is null ? "fileId" : "link", fileId is null ? FieldCodes.Required : FieldCodes.NotAllowed);
        if (link is not null && (link.Length > MaxLinkLength || !Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            throw DomainException.Invalid("link");
        if (description is { Length: > MaxDescriptionLength })
            throw DomainException.Invalid("description", FieldCodes.TooLong);
        DisputeId = disputeId;
        AuthorId = authorId;
        FileId = fileId;
        Link = link;
        Description = description;
    }

    public Guid DisputeId { get; private set; }

    public Guid AuthorId { get; private set; }

    public Guid? FileId { get; private set; }

    public string? Link { get; private set; }

    public string? Description { get; private set; }
}

/// <summary>
/// Evaluation (dictionary; mockup D26): each party rates the other once, 1 to 5, after the validation and within
/// fenetreEvaluation. An administrator's « CorrectionAvis » masks it.
/// </summary>
public sealed class Review : Entity
{
    public const int MaxCommentLength = 1000;

    private Review()
    {
    }

    public Review(TimeProvider clock, Guid prestationId, Guid authorId, Guid targetId, int rating, string? comment)
        : base(clock)
    {
        if (rating is < 1 or > 5)
            throw DomainException.Invalid("rating", FieldCodes.OutOfRange);
        comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (comment is { Length: > MaxCommentLength })
            throw DomainException.Invalid("comment", FieldCodes.TooLong);
        if (authorId == targetId)
            throw new DomainException("FORBIDDEN");
        PrestationId = prestationId;
        AuthorId = authorId;
        TargetId = targetId;
        Rating = rating;
        Comment = comment;
        Status = ReviewStatus.Publiee;
    }

    public Guid PrestationId { get; private set; }

    public Guid AuthorId { get; private set; }

    public Guid TargetId { get; private set; }

    public int Rating { get; private set; }

    public string? Comment { get; private set; }

    public ReviewStatus Status { get; private set; }

    public void Mask(TimeProvider clock)
    {
        Status = ReviewStatus.Masquee;
        Touch(clock);
    }
}
