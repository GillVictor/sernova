using System.Globalization;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Payments.Domain;
using ServNova.Modules.Payments.Infrastructure;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Platform;
using ServNova.Platform.Files;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Payments.Features;

public static class DisputePermissions
{
    public const string Resolve = "disputes.resolve";
}

/// <summary>Who is speaking in a dispute or a review: the viewer's place, never a person's identity for the parties.</summary>
public static class ClosureRoles
{
    public const string Client = "client";
    public const string Provider = "provider";
    public const string Admin = "admin";

    public static string Of(PrestationFacts facts, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return userId == facts.ClientId ? Client : userId == facts.ProviderId ? Provider : Admin;
    }
}

/// <summary>Schema evidence of a dispute (EP-071): a file, through a short-lived signed link, or an https link.</summary>
public sealed record DisputeEvidenceView(Guid Id, string Author, Guid? FileId, string? FileName, string? FileUrl, string? Link, string? Description, DateTimeOffset CreatedAt);

/// <summary>
/// Schema dispute (EP-070 to EP-077). <c>role</c> is the reader's place (client, provider or admin). The parties' names
/// are given to the administrator only; the parties know each other already.
/// </summary>
public sealed record DisputeView(
    Guid Id, Guid PrestationId, string PrestationReference, string PrestationTitle, DisputeReason Reason, string Description,
    DisputeStatus Status, string OpenedBy, string Role, string? ClientName, string? ProviderName, bool HandledByMe,
    DisputeDecision? Decision, string? DecisionReason, DateTimeOffset OpenedAt, DateTimeOffset? DecidedAt,
    IReadOnlyList<DisputeEvidenceView> Evidence, int Version, DateTimeOffset UpdatedAt);

/// <summary>Schema review (EP-073): <c>author</c> is client or provider.</summary>
public sealed record ReviewView(Guid Id, Guid PrestationId, string Author, int Rating, string? Comment, ReviewStatus Status, DateTimeOffset CreatedAt);

/// <summary>The reviews of a prestation as one party sees them (field « review » of the prestation).</summary>
public sealed record PrestationReviewsView(ReviewView? Mine, ReviewView? Received, bool CanReview, DateTimeOffset? Deadline);

public sealed class DisputeViewer(IPaymentsDb db, IPrestationDirectory prestations, IUserDirectory users, IProviderDirectory providers, IFileDirectory files, FileLinks links)
{
    public async Task<DisputeView> ViewAsync(Dispute dispute, Guid viewerId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispute);
        var facts = await prestations.FindAsync(dispute.PrestationId, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        return (await ViewAsync([dispute], new Dictionary<Guid, PrestationFacts> { [facts.Id] = facts }, viewerId, withEvidence: true, cancellationToken))[0];
    }

    public async Task<IReadOnlyList<DisputeView>> ViewAsync(
        IReadOnlyList<Dispute> disputes, IReadOnlyDictionary<Guid, PrestationFacts> facts, Guid viewerId, bool withEvidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(disputes);
        ArgumentNullException.ThrowIfNull(facts);
        if (disputes.Count == 0)
            return [];
        var ids = disputes.Select(d => d.Id).ToList();
        var evidence = withEvidence
            ? await db.DisputeEvidence.AsNoTracking().Where(e => ids.Contains(e.DisputeId)).OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).ToListAsync(cancellationToken)
            : [];
        var fileNames = new Dictionary<Guid, string>();
        foreach (var fileId in evidence.Select(e => e.FileId).OfType<Guid>().Distinct())
        {
            if (await files.FindAsync(fileId, cancellationToken) is { } file)
                fileNames[fileId] = file.OriginalName;
        }

        // Names for the administrator only.
        var isAdmin = disputes.Any(d => facts.TryGetValue(d.PrestationId, out var f) && ClosureRoles.Of(f, viewerId) == ClosureRoles.Admin);
        IReadOnlyDictionary<Guid, UserCard> userCards = new Dictionary<Guid, UserCard>();
        IReadOnlyDictionary<Guid, ProviderCard> providerCards = new Dictionary<Guid, ProviderCard>();
        if (isAdmin)
        {
            var people = facts.Values.SelectMany(f => new[] { f.ClientId, f.ProviderId }).Distinct().ToList();
            userCards = await users.CardsAsync(people, cancellationToken);
            providerCards = await providers.CardsAsync(facts.Values.Select(f => f.ProviderId).Distinct().ToList(), cancellationToken);
        }

        return disputes.Select(d =>
        {
            var f = facts[d.PrestationId];
            var role = ClosureRoles.Of(f, viewerId);
            var admin = role == ClosureRoles.Admin;
            var pieces = evidence.Where(e => e.DisputeId == d.Id)
                .Select(e => new DisputeEvidenceView(e.Id, ClosureRoles.Of(f, e.AuthorId), e.FileId,
                    e.FileId is { } fid ? fileNames.GetValueOrDefault(fid) : null,
                    e.FileId is { } lid ? $"/{Policies.ApiBase}/files/content/{links.Create(lid).Token}" : null,
                    e.Link, e.Description, e.CreatedAt))
                .ToList();
            return new DisputeView(d.Id, d.PrestationId, f.Reference, f.Title, d.Reason, d.Description, d.Status, ClosureRoles.Of(f, d.OpenedBy), role,
                admin ? userCards.GetValueOrDefault(f.ClientId)?.DisplayName : null,
                admin ? providerCards.GetValueOrDefault(f.ProviderId)?.BusinessName ?? userCards.GetValueOrDefault(f.ProviderId)?.DisplayName : null,
                d.HandledBy == viewerId, d.Decision, d.DecisionReason, d.OpenedAt, d.DecidedAt, pieces, d.Version, d.ModifiedAt);
        }).ToList();
    }
}

/// <summary>The checks shared by the dispute routes: who may read and act, and which files may be cited.</summary>
public sealed class DisputeRules(IPaymentsDb db, IPrestationDirectory prestations, ICurrentUser current, IFileDirectory files)
{
    /// <summary>Most pieces one request may cite (an input size, like a text length).</summary>
    public const int MaxFilesPerRequest = 5;

    public async Task<(Dispute Dispute, PrestationFacts Facts)> ForReaderAsync(Guid disputeId, bool tracked, CancellationToken cancellationToken)
    {
        var query = tracked ? db.Disputes : db.Disputes.AsNoTracking();
        var dispute = await query.SingleOrDefaultAsync(d => d.Id == disputeId, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var facts = await prestations.FindAsync(dispute.PrestationId, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (current.Id == facts.ClientId || current.Id == facts.ProviderId)
            return (dispute, facts);
        var permissions = await current.GetPermissionsAsync(cancellationToken);
        if (!permissions.Contains(DisputePermissions.Resolve))
            throw new DomainException("FORBIDDEN");
        return (dispute, facts);
    }

    /// <summary>A cited file belongs to the caller and was sent as a dispute piece (FILE_NOT_OWNED otherwise).</summary>
    public async Task CheckFileAsync(Guid fileId, string field, CancellationToken cancellationToken)
    {
        var file = await files.FindAsync(fileId, cancellationToken) ?? throw DomainException.Invalid(field);
        if (file.OwnerId != current.Id)
            throw new DomainException("FILE_NOT_OWNED");
        if (file.Purpose != FilePurpose.PieceLitige)
            throw DomainException.Invalid(field, FieldCodes.NotAllowed);
    }
}

public sealed record OpenDisputeRequest(DisputeReason? Reason, string? Description, IReadOnlyList<Guid>? EvidenceFileIds);

public sealed class OpenDisputeValidator : AbstractValidator<OpenDisputeRequest>
{
    public OpenDisputeValidator()
    {
        RuleFor(r => r.Reason).NotNull().IsInEnum();
        RuleFor(r => r.Description).NotEmpty().MaximumLength(Dispute.MaxDescriptionLength);
        RuleFor(r => r.EvidenceFileIds).Must(f => f is null || f.Count <= DisputeRules.MaxFilesPerRequest)
            .WithErrorCode(FieldCodes.TooLong);
    }
}

/// <summary>
/// EP-070: POST /prestations/{id}/disputes. A party contests: the prestation becomes « Contestée » (the automatic
/// validation stops) and the other party is told. The cited files are the opener's dispute pieces.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations")]
public sealed class OpenDisputeEndpoint(
    IPaymentsDb db, TimeProvider clock, ICurrentUser current, IPrestationClosure closure, DisputeRules rules, DisputeViewer viewer, IUserDirectory users) : ControllerBase
{
    [HttpPost("{id:guid}/disputes")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    [ServNova.Platform.Idempotency.Idempotent]
    public async Task<IActionResult> Post(Guid id, OpenDisputeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var me = current.Id;
        var fileIds = (request.EvidenceFileIds ?? []).Distinct().ToList();
        foreach (var fileId in fileIds)
            await rules.CheckFileAsync(fileId, "evidenceFileIds", cancellationToken);

        var language = (await users.CardsAsync([me], cancellationToken)).GetValueOrDefault(me)?.Language;
        var label = NotificationTexts.Render($"dispute.reason.{request.Reason}", language, new Dictionary<string, string>());
        // The state machine says whether the prestation can be contested by this party now.
        var facts = await closure.OpenDisputeAsync(id, me, label, cancellationToken);
        if (await db.Disputes.AnyAsync(d => d.PrestationId == id, cancellationToken))
            throw new DomainException("DISPUTE_ALREADY_OPEN");

        var target = me == facts.ClientId ? facts.ProviderId : facts.ClientId;
        var dispute = new Dispute(clock, id, me, target, request.Reason!.Value, request.Description!);
        db.Disputes.Add(dispute);
        foreach (var fileId in fileIds)
            db.DisputeEvidence.Add(new DisputeEvidence(clock, dispute.Id, me, fileId, null, null));
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await viewer.ViewAsync(dispute, me, cancellationToken));
    }
}

public sealed record AddDisputeEvidenceRequest(Guid? FileId, string? Link, string? Description);

/// <summary>EP-071: POST /disputes/{id}/evidence. A party adds a piece until the decision (DISPUTE_CLOSED).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/disputes")]
public sealed class DisputeEndpoint(IPaymentsDb db, TimeProvider clock, ICurrentUser current, DisputeRules rules, DisputeViewer viewer) : ControllerBase
{
    /// <summary>EP-072: GET /disputes/{id}. A party, or an administrator with disputes.resolve (403 otherwise).</summary>
    [HttpGet("{id:guid}")]
    public async Task<DisputeView> Get(Guid id, CancellationToken cancellationToken)
    {
        var (dispute, _) = await rules.ForReaderAsync(id, tracked: false, cancellationToken);
        return await viewer.ViewAsync(dispute, current.Id, cancellationToken);
    }

    [HttpPost("{id:guid}/evidence")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    public async Task<IActionResult> AddEvidence(Guid id, AddDisputeEvidenceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (dispute, facts) = await rules.ForReaderAsync(id, tracked: true, cancellationToken);
        if (!dispute.IsParty(current.Id))
            throw new DomainException("FORBIDDEN");
        dispute.EnsureOpen();
        if (request.FileId is { } fileId)
            await rules.CheckFileAsync(fileId, "fileId", cancellationToken);
        var evidence = new DisputeEvidence(clock, dispute.Id, current.Id, request.FileId, request.Link, request.Description);
        db.DisputeEvidence.Add(evidence);
        await db.SaveChangesAsync(cancellationToken);
        var view = await viewer.ViewAsync(dispute, current.Id, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, view.Evidence.Single(e => e.Id == evidence.Id) with { Author = ClosureRoles.Of(facts, current.Id) });
    }
}

/// <summary>EP-074: GET /admin/disputes (disputes.resolve), oldest open first, filtered by status.</summary>
[ApiController]
[RequirePermission(DisputePermissions.Resolve)]
[Route(Policies.ApiBase + "/admin/disputes")]
public sealed class AdminDisputesEndpoint(
    IPaymentsDb db, TimeProvider clock, ICurrentUser current, IPrestationDirectory prestations, IPrestationClosure closure, DisputeViewer viewer,
    IAccountSanctions sanctions, IActionLog actionLog, IUserDirectory users) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<DisputeView>> List(DisputeStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var offset = 0;
        if (cursor is not null && (!Cursor.TryDecode(cursor, out var raw) || !int.TryParse(raw, CultureInfo.InvariantCulture, out offset) || offset < 0))
            throw DomainException.Invalid("cursor");
        var query = db.Disputes.AsNoTracking();
        if (status is { } s)
            query = query.Where(d => d.Status == s);
        var page = await query.OrderBy(d => d.Status == DisputeStatus.Resolu).ThenBy(d => d.OpenedAt).ThenBy(d => d.Id)
            .Skip(offset).Take(take + 1).ToListAsync(cancellationToken);
        var facts = await prestations.FindManyAsync(page.Select(d => d.PrestationId).Distinct().ToList(), cancellationToken);
        var items = await viewer.ViewAsync(page.Take(take).Where(d => facts.ContainsKey(d.PrestationId)).ToList(), facts, current.Id, withEvidence: false, cancellationToken);
        var next = page.Count > take ? Cursor.Encode((offset + take).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<DisputeView>(items, next);
    }

    /// <summary>EP-075: Ouvert to EnTraitement; the administrator becomes its handler.</summary>
    [HttpPost("{id:guid}/take")]
    public async Task<DisputeView> Take(Guid id, CancellationToken cancellationToken)
    {
        var dispute = await db.Disputes.SingleOrDefaultAsync(d => d.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        dispute.Take(clock, current.Id);
        actionLog.Record(new ActionRecord(current.Id, "disputes.take", "dispute", dispute.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ViewAsync(dispute, current.Id, cancellationToken);
    }

    /// <summary>
    /// EP-077: the handler decides with a reason. « RevocationPrestation » revokes the prestation, any other decision
    /// validates it; « Suspension » also suspends the targeted party's account; « CorrectionAvis » masks the reviews
    /// of the prestation. No money moves (D53). Logged.
    /// </summary>
    [HttpPost("{id:guid}/decide")]
    public async Task<DisputeView> Decide(Guid id, DecideDisputeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var dispute = await db.Disputes.SingleOrDefaultAsync(d => d.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (request.Decision is not { } decision)
            throw DomainException.Invalid("decision", FieldCodes.Required);
        dispute.Decide(clock, current.Id, decision, request.Reason);

        var language = (await users.CardsAsync([current.Id], cancellationToken)).GetValueOrDefault(current.Id)?.Language;
        var label = NotificationTexts.Render($"dispute.decision.{decision}", language, new Dictionary<string, string>());
        var historyReason = $"{label} : {dispute.DecisionReason}";
        if (historyReason.Length > 300)
            historyReason = historyReason[..299] + "…";
        await closure.DecideAsync(dispute.PrestationId, current.Id, decision == DisputeDecision.RevocationPrestation, historyReason, cancellationToken);

        if (decision == DisputeDecision.CorrectionAvis)
        {
            foreach (var review in await db.Reviews.Where(r => r.PrestationId == dispute.PrestationId && r.Status != ReviewStatus.Masquee).ToListAsync(cancellationToken))
                review.Mask(clock);
        }

        actionLog.Record(new ActionRecord(current.Id, "disputes.decide", "dispute", dispute.Id.ToString(),
            JsonSerializer.Serialize(new { decision = decision.ToString(), reason = dispute.DecisionReason, prestationId = dispute.PrestationId })));
        await db.SaveChangesAsync(cancellationToken);

        // After the decision is saved: the suspension saves by itself and revokes the sessions.
        if (decision == DisputeDecision.Suspension)
            await sanctions.SuspendAsync(dispute.TargetId, current.Id, dispute.DecisionReason!, cancellationToken);
        return await viewer.ViewAsync(dispute, current.Id, cancellationToken);
    }
}

public sealed record DecideDisputeRequest(DisputeDecision? Decision, string? Reason);

public sealed class DecideDisputeValidator : AbstractValidator<DecideDisputeRequest>
{
    public DecideDisputeValidator()
    {
        RuleFor(r => r.Decision).NotNull().IsInEnum();
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(Dispute.MaxDecisionReasonLength);
    }
}

public sealed record SubmitReviewRequest(int? Rating, string? Comment);

public sealed class SubmitReviewValidator : AbstractValidator<SubmitReviewRequest>
{
    public SubmitReviewValidator()
    {
        RuleFor(r => r.Rating).NotNull().InclusiveBetween(1, 5);
        RuleFor(r => r.Comment).MaximumLength(Review.MaxCommentLength);
    }
}

/// <summary>
/// EP-073: POST /prestations/{id}/reviews. Each party rates the other once, after the validation and within
/// fenetreEvaluation (REVIEW_WINDOW_CLOSED after). The rated party is told.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations")]
public sealed class SubmitReviewEndpoint(
    IPaymentsDb db, TimeProvider clock, ICurrentUser current, IPrestationDirectory prestations, ReviewRules rules, INotifier notifier, IUserDirectory users) : ControllerBase
{
    [HttpPost("{id:guid}/reviews")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    public async Task<IActionResult> Post(Guid id, SubmitReviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var me = current.Id;
        var facts = await prestations.FindAsync(id, cancellationToken);
        if (facts is null || (facts.ClientId != me && facts.ProviderId != me))
            throw new DomainException("NOT_FOUND");
        if (facts.Status != "Validee")
            throw new DomainException("PRESTATION_NOT_VALIDATED");
        if (clock.GetUtcNow() >= await rules.DeadlineAsync(facts, cancellationToken))
            throw new DomainException("REVIEW_WINDOW_CLOSED");
        if (await db.Reviews.AnyAsync(r => r.PrestationId == id && r.AuthorId == me, cancellationToken))
            throw new DomainException("REVIEW_ALREADY_SUBMITTED");

        var target = me == facts.ClientId ? facts.ProviderId : facts.ClientId;
        var review = new Review(clock, id, me, target, request.Rating ?? 0, request.Comment);
        db.Reviews.Add(review);
        var language = (await users.CardsAsync([target], cancellationToken)).GetValueOrDefault(target)?.Language;
        notifier.Notify(target, language, NotificationType.EvaluationRecue, "review.received",
            new Dictionary<string, string> { ["reference"] = facts.Reference, ["rating"] = review.Rating.ToString(CultureInfo.InvariantCulture) }, id);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ReviewRules.View(review, facts));
    }
}

public sealed class ReviewRules(IPlatformParameters parameters)
{
    /// <summary>The prestation was validated at its last change: the window starts there.</summary>
    public async Task<DateTimeOffset> DeadlineAsync(PrestationFacts facts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.UpdatedAt + TimeSpan.FromDays(await parameters.GetIntAsync(ParameterKeys.ReviewWindowDays, cancellationToken));
    }

    public static ReviewView View(Review review, PrestationFacts facts)
    {
        ArgumentNullException.ThrowIfNull(review);
        return new(review.Id, review.PrestationId, ClosureRoles.Of(facts, review.AuthorId), review.Rating, review.Comment, review.Status, review.CreatedAt);
    }
}

/// <summary>Implements <see cref="IClosureLedger"/>: the dispute and the reviews shown in the prestation view.</summary>
public sealed class ClosureLedger(IPaymentsDb db, IPrestationDirectory prestations, DisputeViewer viewer, ReviewRules rules, TimeProvider clock) : IClosureLedger
{
    public async Task<(object? Dispute, object? Review)> ForPrestationAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default)
    {
        var facts = await prestations.FindAsync(prestationId, cancellationToken);
        if (facts is null)
            return (null, null);
        var dispute = await db.Disputes.AsNoTracking().SingleOrDefaultAsync(d => d.PrestationId == prestationId, cancellationToken);
        object? disputeView = dispute is null
            ? null
            : (await viewer.ViewAsync([dispute], new Dictionary<Guid, PrestationFacts> { [facts.Id] = facts }, viewerId, withEvidence: true, cancellationToken))[0];

        if (viewerId != facts.ClientId && viewerId != facts.ProviderId)
            return (disputeView, null);
        var reviews = await db.Reviews.AsNoTracking().Where(r => r.PrestationId == prestationId).ToListAsync(cancellationToken);
        var mine = reviews.SingleOrDefault(r => r.AuthorId == viewerId);
        var received = reviews.SingleOrDefault(r => r.TargetId == viewerId && r.Status != ReviewStatus.Masquee);
        DateTimeOffset? deadline = facts.Status == "Validee" ? await rules.DeadlineAsync(facts, cancellationToken) : null;
        var canReview = mine is null && deadline is { } d && clock.GetUtcNow() < d;
        return (disputeView, new PrestationReviewsView(
            mine is null ? null : ReviewRules.View(mine, facts), received is null ? null : ReviewRules.View(received, facts), canReview, deadline));
    }
}

/// <summary>Implements <see cref="IReviewDirectory"/> for Accounts: ratings from the published reviews.</summary>
public sealed class ReviewDirectory(IPaymentsDb db, IUserDirectory users) : IReviewDirectory
{
    public async Task<IReadOnlyDictionary<Guid, RatingSummary>> RatingsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
            return new Dictionary<Guid, RatingSummary>();
        var rows = await db.Reviews.AsNoTracking()
            .Where(r => userIds.Contains(r.TargetId) && r.Status == ReviewStatus.Publiee)
            .GroupBy(r => r.TargetId)
            .Select(g => new { g.Key, Count = g.Count(), Sum = g.Sum(r => r.Rating) })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Key, r => new RatingSummary(Math.Round((decimal)r.Sum / r.Count, 2, MidpointRounding.AwayFromZero), r.Count));
    }

    public async Task<IReadOnlyList<PublicReview>> ReceivedAsync(Guid userId, int offset, int take, CancellationToken cancellationToken = default)
    {
        var rows = await db.Reviews.AsNoTracking()
            .Where(r => r.TargetId == userId && r.Status == ReviewStatus.Publiee)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip(offset).Take(take).ToListAsync(cancellationToken);
        var names = await users.CardsAsync(rows.Select(r => r.AuthorId).Distinct().ToList(), cancellationToken);
        return rows.Select(r => new PublicReview(r.Id, r.Rating, r.Comment, names.GetValueOrDefault(r.AuthorId)?.DisplayName, r.CreatedAt)).ToList();
    }
}

/// <summary>Dispute pieces are read by the parties of the dispute and by the administrators who resolve disputes.</summary>
public sealed class DisputeFilesRule(IPaymentsDb db) : IFileAccessRule
{
    public async Task<bool> AllowsAsync(StoredFile file, Guid readerId, IReadOnlySet<string> readerPermissions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(readerPermissions);
        if (file.Purpose != FilePurpose.PieceLitige)
            return false;
        if (file.OwnerId == readerId || readerPermissions.Contains(DisputePermissions.Resolve))
            return true;
        var disputeIds = db.DisputeEvidence.Where(e => e.FileId == file.Id).Select(e => e.DisputeId);
        return await db.Disputes.AnyAsync(d => disputeIds.Contains(d.Id) && (d.OpenedBy == readerId || d.TargetId == readerId), cancellationToken);
    }
}
