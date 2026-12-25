using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Catalog.Contracts;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.Platform;
using ServNova.Platform.Files;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Transactions.Features.Prestations;

public static class PrestationPermissions
{
    public const string Supervise = "prestations.supervise";
}

/// <summary>Implements <see cref="IPrestationOpener"/>: voie A, the prestation born from an accepted order.</summary>
public sealed class PrestationOpener(
    ITransactionsDb db, TimeProvider clock, IStatusHistory history, IPlatformParameters parameters, PrestationViewer viewer, ISlotBook slots, IPaymentPlanner payments)
    : IPrestationOpener
{
    public const string Sequence = "transactions.prestation_number";

    public async Task<Guid> OpenFromOrderAsync(OrderAgreement agreement, Guid acceptedBy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        var rate = await parameters.GetIntAsync(ParameterKeys.CommissionRate, cancellationToken);
        var terms = new FrozenTerms(agreement.Description.Trim(), agreement.Price.Amount, agreement.Price.Currency, agreement.Deposit, agreement.Delay,
            agreement.StartsAt, agreement.Modality, agreement.Place, agreement.HandoverMode, agreement.DeliveryFee, rate, agreement.PlaceLocationId);
        var reference = await References.NextAsync(db.Database, Sequence, "SN", clock, cancellationToken);
        var prestation = Prestation.FromOrder(clock, reference, agreement.OrderId, agreement.ClientId, agreement.ProviderId, agreement.Title, terms, agreement.Quote);
        db.Prestations.Add(prestation);
        await history.RecordAsync(TrackedObject.Prestation, prestation.Id, null, prestation.Status.ToString(), acceptedBy, cancellationToken: cancellationToken);
        return prestation.Id;
    }

    public async Task<Guid> OpenFromProposalAsync(ProposalAgreement agreement, Guid selectedBy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        var rate = await parameters.GetIntAsync(ParameterKeys.CommissionRate, cancellationToken);
        var terms = new FrozenTerms(agreement.Description.Trim(), agreement.Price.Amount, agreement.Price.Currency, agreement.Deposit, agreement.Delay,
            agreement.StartsAt, agreement.Modality, agreement.Place, null, null, rate);
        var slot = agreement.StartsAt is { } start ? await slots.ReserveAsync(agreement.ProviderId, start, cancellationToken) : null;
        var reference = await References.NextAsync(db.Database, Sequence, "SN", clock, cancellationToken);
        var prestation = Prestation.FromProposal(clock, reference, agreement.ProposalId, agreement.ClientId, agreement.ProviderId, agreement.Title, terms, slot, agreement.Quote);
        db.Prestations.Add(prestation);
        await history.RecordAsync(TrackedObject.Prestation, prestation.Id, null, prestation.Status.ToString(), selectedBy, cancellationToken: cancellationToken);
        // Scheduled at birth: the agreed deposit is expected now, as after EP-118 in voie A.
        if (terms.Deposit is > 0 and var deposit)
        {
            await payments.ExpectAsync(new PaymentExpectation(prestation.Id, prestation.Reference, prestation.ClientId, prestation.ProviderId,
                ExpectedPaymentKind.Deposit, new Money(deposit, terms.Currency), terms.CommissionRate), cancellationToken);
        }

        return prestation.Id;
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> ForProposalsAsync(IReadOnlyCollection<Guid> proposalIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposalIds);
        if (proposalIds.Count == 0)
            return new Dictionary<Guid, Guid>();
        return await db.Prestations.AsNoTracking().Where(p => p.ProposalId != null && proposalIds.Contains(p.ProposalId.Value))
            .ToDictionaryAsync(p => p.ProposalId!.Value, p => p.Id, cancellationToken);
    }

    public async Task<object> ViewAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, prestationId, viewerId, cancellationToken);
        return await viewer.ViewAsync(prestation, viewerId, party, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> ForOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
            return new Dictionary<Guid, Guid>();
        return await db.Prestations.AsNoTracking().Where(p => p.OrderId != null && orderIds.Contains(p.OrderId.Value))
            .ToDictionaryAsync(p => p.OrderId!.Value, p => p.Id, cancellationToken);
    }
}

/// <summary>Read access: a party, or an administrator who supervises the prestations (read only).</summary>
public sealed class PrestationReader(ITransactionsDb db, ICurrentUser current)
{
    public async Task<(Prestation Prestation, Party Party)> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var prestation = await db.Prestations.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        if (prestation.PartyOf(current.Id) is { } party)
            return (prestation, party);
        if ((await current.GetPermissionsAsync(cancellationToken)).Contains(PrestationPermissions.Supervise))
            return (prestation, Party.Admin);
        throw new DomainException("NOT_FOUND");
    }
}

/// <summary>EP-065: GET /prestations?role=client|provider&amp;status=. The caller's prestations, newest first.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations")]
public sealed class ListPrestationsEndpoint(ITransactionsDb db, ICurrentUser current, PrestationViewer viewer, Messages.UnreadMessages unread) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<PrestationSummaryView>> Get(string? role, PrestationStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var me = current.Id;
        var query = db.Prestations.AsNoTracking();
        query = role switch
        {
            null or "" => query.Where(p => p.ClientId == me || p.ProviderId == me),
            Roles.Client => query.Where(p => p.ClientId == me),
            Roles.Provider => query.Where(p => p.ProviderId == me),
            _ => throw DomainException.Invalid("role"),
        };
        if (status is { } s)
            query = query.Where(p => p.Status == s);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var before))
                throw DomainException.Invalid("cursor");
            query = query.Where(p => p.Id.CompareTo(before) < 0);
        }

        var rows = await query.OrderByDescending(p => p.Id).Take(take + 1).ToListAsync(cancellationToken);
        var names = await viewer.CounterpartNamesAsync(rows.Take(take), me, cancellationToken);
        var waiting = await unread.CountAsync(rows.Select(p => p.Id).ToList(), me, cancellationToken);
        var views = rows.Select(p => PrestationViewer.Summary(p, names.GetValueOrDefault(p.Id), waiting.GetValueOrDefault(p.Id))).ToList();
        return CursorPage.From(views, take, v => v.Id.ToString());
    }
}

/// <summary>EP-066 detail (with an ETag), EP-067 history, EP-068 evidence: a party or a supervising administrator.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations")]
public sealed class ReadPrestationEndpoints(ITransactionsDb db, ICurrentUser current, PrestationReader reader, PrestationViewer viewer) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<PrestationView> Get(Guid id, CancellationToken cancellationToken)
    {
        var (prestation, party) = await reader.ReadAsync(id, cancellationToken);
        Response.Headers.ETag = Versions.ETag(prestation.Version);
        return await viewer.ViewAsync(prestation, current.Id, party, cancellationToken);
    }

    [HttpGet("{id:guid}/history")]
    public async Task<IReadOnlyList<StatusHistoryView>> History(Guid id, CancellationToken cancellationToken)
    {
        var (prestation, _) = await reader.ReadAsync(id, cancellationToken);
        var ids = prestation.OrderId is { } orderId ? new[] { prestation.Id, orderId } : [prestation.Id];
        // The order ends where the prestation begins: its lines come first, then each object's in sequence.
        var lines = await db.StatusHistory.AsNoTracking().Where(h => ids.Contains(h.ObjectId))
            .OrderBy(h => h.ObjectType == TrackedObject.Prestation).ThenBy(h => h.Sequence).ToListAsync(cancellationToken);
        return lines.Select(h => new StatusHistoryView(h.From, h.To, PrestationViewer.ActorRole(prestation, h.ActorId), h.Reason, h.At)).ToList();
    }

    [HttpGet("{id:guid}/evidence")]
    public async Task<IReadOnlyList<EvidenceView>> Evidence(Guid id, CancellationToken cancellationToken)
    {
        var (prestation, _) = await reader.ReadAsync(id, cancellationToken);
        var rows = await db.Evidence.AsNoTracking().Where(e => e.PrestationId == id).OrderBy(e => e.CreatedAt).ToListAsync(cancellationToken);
        return rows.Select(e => EvidenceViews.Of(prestation, e)).ToList();
    }
}

public static class EvidenceViews
{
    public static EvidenceView Of(Prestation p, Evidence e) =>
        new(e.Id, e.Type, e.FileId, e.Link, e.Description, PrestationViewer.ActorRole(p, e.AuthorId), e.CreatedAt);
}

public sealed record ReasonRequest(string? Reason);

public sealed record AddEvidenceRequest(EvidenceType? Type, Guid? FileId, string? Url, string? Description);

public sealed class AddEvidenceValidator : AbstractValidator<AddEvidenceRequest>
{
    public AddEvidenceValidator() => RuleFor(r => r.Type).NotNull();
}

/// <summary>
/// The transitions of a prestation sent by its parties (EP-062, EP-064, EP-069, EP-118 to EP-120) and the evidence
/// (EP-063). Each goes through <see cref="Prestation"/>, then <see cref="PrestationMachine"/>; If-Match is honoured.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations")]
public sealed class PrestationActionsEndpoint(
    ITransactionsDb db, TimeProvider clock, ICurrentUser current, PrestationMachine machine, PrestationViewer viewer, ISlotBook slots,
    IDepositGate deposits, IDeliveryGate deliveries, IPlatformParameters parameters, IFileDirectory files, IProposalOrigin origins,
    Deliveries.DeliveryMachine deliveryMachine) : ControllerBase
{
    /// <summary>EP-118: the client validates the terms; the slot that contains the start is reserved (SLOT_TAKEN otherwise).</summary>
    [HttpPost("{id:guid}/conditions/accept")]
    public Task<PrestationView> AcceptTerms(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, async (p, party) =>
        {
            var slot = p.Terms.StartsAt is { } start && party == Party.Client && p.Status == PrestationStatus.EnAttenteDeValidation
                ? await slots.ReserveAsync(p.ProviderId, start, cancellationToken)
                : null;
            return p.AcceptTerms(clock, party, slot);
        }, cancellationToken);

    /// <summary>EP-119: the client refuses the terms, with a reason.</summary>
    [HttpPost("{id:guid}/conditions/refuse")]
    public Task<PrestationView> RefuseTerms(Guid id, ReasonRequest request, CancellationToken cancellationToken) =>
        ApplyAsync(id, (p, party) => Task.FromResult(p.RefuseTerms(clock, party, request?.Reason)), cancellationToken);

    /// <summary>EP-062: the provider starts (start reached, deposit confirmed if agreed).</summary>
    [HttpPost("{id:guid}/start")]
    public Task<PrestationView> Start(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, async (p, party) => p.Start(clock, party, p.Terms.Deposit is > 0 && await deposits.IsDepositConfirmedAsync(p.Id, cancellationToken)), cancellationToken);

    /// <summary>EP-064: the provider declares it completed (one evidence at least); the 72 h window opens.</summary>
    [HttpPost("{id:guid}/complete")]
    public Task<PrestationView> Complete(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, async (p, party) =>
        {
            var hasEvidence = await db.Evidence.AnyAsync(e => e.PrestationId == p.Id, cancellationToken);
            var delivered = await deliveries.IsDeliveryConfirmedAsync(p.Id, cancellationToken);
            var window = TimeSpan.FromHours(await parameters.GetIntAsync(ParameterKeys.DisputeWindowHours, cancellationToken));
            return p.Complete(clock, party, hasEvidence, delivered, window);
        }, cancellationToken);

    /// <summary>EP-069: the client validates the completed prestation.</summary>
    [HttpPost("{id:guid}/validate")]
    public Task<PrestationView> Validate(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, (p, party) => Task.FromResult(p.Validate(clock, party)), cancellationToken);

    /// <summary>EP-120: a party revokes a scheduled or running prestation, with a reason (D56); the slot is freed.</summary>
    [HttpPost("{id:guid}/revoke")]
    public Task<PrestationView> Revoke(Guid id, ReasonRequest request, CancellationToken cancellationToken) =>
        ApplyAsync(id, async (p, party) =>
        {
            var transition = p.Revoke(clock, party, request?.Reason);
            if (p.SlotId is { } slot)
                await slots.ReleaseAsync(slot, cancellationToken);
            // Voie B: revoked before it started, the request may reopen (state machine, section 2).
            if (p.ProposalId is { } proposal && transition.From == PrestationStatus.Planifiee)
                await origins.RevokedBeforeStartAsync(proposal, cancellationToken);
            // A delivery not confirmed yet stops with the sale (D78).
            if (await db.Deliveries.SingleOrDefaultAsync(d => d.PrestationId == p.Id, cancellationToken) is { } delivery
                && delivery.Cancel(clock, request?.Reason) is { } stopped)
                await deliveryMachine.AppliedAsync(delivery, p, stopped, current.Id, cancellationToken);
            return transition;
        }, cancellationToken);

    /// <summary>
    /// EP-127 (D75): after a revocation made by the client or the system, the provider invites the client to order
    /// again, once. Nothing changes in the status: the client resumes with a new order (EP-051, resumesPrestationId).
    /// </summary>
    [HttpPost("{id:guid}/resume-proposal")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    public async Task<PrestationView> ProposeResume(Guid id, CancellationToken cancellationToken)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        var revoker = await viewer.RevokerAsync(prestation.Id, cancellationToken);
        prestation.ProposeResume(clock, party, revoker == prestation.ProviderId);
        await machine.ResumeProposedAsync(prestation, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ViewAsync(prestation, current.Id, party, cancellationToken);
    }

    /// <summary>EP-063: a party adds a file of their own (purpose Justificatif) or an https link.</summary>
    [HttpPost("{id:guid}/evidence")]
    public async Task<IActionResult> AddEvidence(Guid id, AddEvidenceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (prestation, _) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        prestation.EnsureAcceptsEvidence();
        if (request.FileId is { } fileId)
        {
            var file = await files.FindAsync(fileId, cancellationToken) ?? throw DomainException.Invalid("fileId");
            if (file.OwnerId != current.Id)
                throw new DomainException("FILE_NOT_OWNED");
            if (file.Purpose != FilePurpose.Justificatif)
                throw DomainException.Invalid("fileId", FieldCodes.NotAllowed);
        }

        var evidence = new Evidence(clock, prestation.Id, current.Id, request.Type!.Value, request.FileId, request.Url, request.Description);
        db.Evidence.Add(evidence);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, EvidenceViews.Of(prestation, evidence));
    }

    private async Task<PrestationView> ApplyAsync(Guid id, Func<Prestation, Party, Task<Transition>> action, CancellationToken cancellationToken)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        Versions.Check(Request, prestation.Version);
        var transition = await action(prestation, party);
        await machine.AppliedAsync(prestation, transition, current.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        Response.Headers.ETag = Versions.ETag(prestation.Version);
        return await viewer.ViewAsync(prestation, current.Id, party, cancellationToken);
    }
}

/// <summary>Scheduled task (section 7): terms not validated within delaiValidationConditions; the prestation is revoked.</summary>
public sealed class ExpireUnvalidatedTermsTask(ITransactionsDb db, TimeProvider clock, IPlatformParameters parameters, PrestationMachine machine)
    : Platform.Scheduling.IScheduledTask
{
    public string Name => "prestations.terms-expiry";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var delay = TimeSpan.FromHours(await parameters.GetIntAsync(ParameterKeys.TermsValidationHours, cancellationToken));
        var limit = clock.GetUtcNow() - delay;
        var due = await db.Prestations.Where(p => p.Status == PrestationStatus.EnAttenteDeValidation && p.CreatedAt <= limit)
            .OrderBy(p => p.CreatedAt).Take(200).ToListAsync(cancellationToken);
        foreach (var prestation in due)
            await machine.AppliedAsync(prestation, prestation.ExpireTerms(clock, prestation.CreatedAt + delay), null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return due.Count;
    }
}

/// <summary>The other party of a prestation reads its evidence files (IFileAccessRule).</summary>
public sealed class EvidenceFilesRule(ITransactionsDb db) : IFileAccessRule
{
    public async Task<bool> AllowsAsync(StoredFile file, Guid readerId, IReadOnlySet<string> readerPermissions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(readerPermissions);
        if (file.Purpose != FilePurpose.Justificatif)
            return false;
        var prestationIds = db.Evidence.Where(e => e.FileId == file.Id).Select(e => e.PrestationId);
        return await db.Prestations.AnyAsync(p => prestationIds.Contains(p.Id)
            && (p.ClientId == readerId || p.ProviderId == readerId || readerPermissions.Contains(PrestationPermissions.Supervise)
                || (p.Status == PrestationStatus.Contestee && readerPermissions.Contains("disputes.resolve"))), cancellationToken);
    }
}

/// <summary>Implements <see cref="IPrestationDirectory"/> for the Payments module.</summary>
public sealed class PrestationDirectory(ITransactionsDb db) : IPrestationDirectory
{
    public async Task<PrestationFacts?> FindAsync(Guid prestationId, CancellationToken cancellationToken = default) =>
        (await FindManyAsync([prestationId], cancellationToken)).GetValueOrDefault(prestationId);

    public async Task<IReadOnlyDictionary<Guid, PrestationFacts>> FindManyAsync(IReadOnlyCollection<Guid> prestationIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prestationIds);
        if (prestationIds.Count == 0)
            return new Dictionary<Guid, PrestationFacts>();
        var rows = await db.Prestations.AsNoTracking().Where(p => prestationIds.Contains(p.Id)).ToListAsync(cancellationToken);
        return rows.ToDictionary(p => p.Id, p => new PrestationFacts(p.Id, p.Reference, p.Title, p.ClientId, p.ProviderId, p.Status.ToString(), p.ModifiedAt));
    }
}

/// <summary>The closing transitions driven by the Payments module (D76), through the state machine.</summary>
public sealed class PrestationClosure(ITransactionsDb db, TimeProvider clock, PrestationMachine machine, Deliveries.DeliveryMachine deliveryMachine) : IPrestationClosure
{
    public async Task<PrestationFacts> OpenDisputeAsync(Guid prestationId, Guid actorId, string reason, CancellationToken cancellationToken = default)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, prestationId, actorId, cancellationToken);
        var transition = prestation.Dispute(clock, party, reason);
        await machine.AppliedAsync(prestation, transition, actorId, cancellationToken);
        return new PrestationFacts(prestation.Id, prestation.Reference, prestation.Title, prestation.ClientId, prestation.ProviderId,
            prestation.Status.ToString(), prestation.ModifiedAt);
    }

    public async Task DecideAsync(Guid prestationId, Guid adminId, bool revoke, string reason, CancellationToken cancellationToken = default)
    {
        var prestation = await db.Prestations.SingleOrDefaultAsync(p => p.Id == prestationId, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        var transition = prestation.Decide(clock, Party.Admin, revoke, reason);
        await machine.AppliedAsync(prestation, transition, adminId, cancellationToken);
        if (revoke && await db.Deliveries.SingleOrDefaultAsync(d => d.PrestationId == prestationId, cancellationToken) is { } delivery
            && delivery.Cancel(clock, reason) is { } stopped)
            await deliveryMachine.AppliedAsync(delivery, prestation, stopped, adminId, cancellationToken);
    }
}

/// <summary>Scheduled task (section 7, « Validation automatique »): a completed prestation not contested within fenetreContestation is validated.</summary>
public sealed class AutoValidatePrestationsTask(ITransactionsDb db, TimeProvider clock, PrestationMachine machine) : Platform.Scheduling.IScheduledTask
{
    public string Name => "prestations.auto-validation";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.Prestations.Where(p => p.Status == PrestationStatus.Terminee && p.ValidationDeadline <= now)
            .OrderBy(p => p.ValidationDeadline).Take(100).ToListAsync(cancellationToken);
        foreach (var prestation in due)
            await machine.AppliedAsync(prestation, prestation.AutoValidate(clock), null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return due.Count;
    }
}
