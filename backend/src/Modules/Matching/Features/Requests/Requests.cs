using System.Globalization;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Contracts;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Matching.Domain;
using ServNova.Modules.Matching.Features.Orders;
using ServNova.Modules.Matching.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Features.Quotes;
using ServNova.Platform;
using ServNova.Platform.Idempotency;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Matching.Features.Requests;

/// <summary>
/// Schema request (EP-039 to EP-043). <c>role</c> is the reader's place: « client » (the author) or « provider ». The
/// client's identity and contact details are never given to a provider (EP-040); a provider sees their own proposal.
/// </summary>
public sealed record RequestView(
    Guid Id, string Title, string Description, Guid CategoryId, string? CategoryName, Guid? LocationId, string? Location, RequestPlace? Place, DateOnly? Deadline,
    Money? Budget, string Currency, RequestStatus Status, DateTimeOffset ExpiresAt, int RecipientCount, int ProposalCount, int MaxProposals,
    string Role, Guid? MyProposalId, ProposalStatus? MyProposalStatus, Guid? PrestationId, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>Schema requestFeedItem (EP-043).</summary>
public sealed record RequestFeedItemView(RequestView Request, int ProposalCount, int MaxProposals);

/// <summary>Schema requestCreated (EP-038).</summary>
public sealed record RequestCreatedView(Guid RequestId, int RecipientCount);

/// <summary>Schema proposal (EP-044 to EP-050). The provider's public card comes with it for the client (EP-048).</summary>
public sealed record ProposalView(
    Guid Id, Guid RequestId, string RequestTitle, Money Price, Money? Deposit, string? Delay, DateTimeOffset? StartDate, string? Conditions,
    ProposalStatus Status, string? Reason, Guid? PrestationId, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    QuoteView? Quote = null);

/// <summary>What a client sees of a proposer: public card only (businessName, level, rating, district).</summary>
public sealed record ProposerView(Guid Id, string BusinessName, VerificationLevel Level, decimal? Rating, int ReviewCount, string? City, string? Quartier);

/// <summary>One line of EP-048.</summary>
public sealed record ReceivedProposalView(ProposalView Proposal, ProposerView? Provider);

public static class RequestRoles
{
    public const string Client = "client";
    public const string Provider = "provider";
    public const string Admin = "admin";
    public const string Supervise = "prestations.supervise";
}

/// <summary>Builds the views of requests and proposals; names come from Catalog and Accounts, never a contact.</summary>
public sealed class RequestViewer(IMatchingDb db, IRequestAudience audience, IUserDirectory users, IPrestationOpener prestations)
{
    public async Task<IReadOnlyList<RequestView>> ViewAsync(IReadOnlyList<ServiceRequest> requests, Guid viewerId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requests);
        if (requests.Count == 0)
            return [];
        var ids = requests.Select(r => r.Id).ToList();
        var counts = await db.Proposals.AsNoTracking().Where(p => ids.Contains(p.RequestId) && p.Status != ProposalStatus.Retiree)
            .GroupBy(p => p.RequestId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        var mine = await db.Proposals.AsNoTracking().Where(p => ids.Contains(p.RequestId) && p.ProviderId == viewerId)
            .ToDictionaryAsync(p => p.RequestId, cancellationToken);
        var selected = await db.Proposals.AsNoTracking().Where(p => ids.Contains(p.RequestId) && p.Status == ProposalStatus.Retenue)
            .Select(p => new { p.RequestId, p.Id }).ToListAsync(cancellationToken);
        var born = await prestations.ForProposalsAsync(selected.Select(s => s.Id).ToList(), cancellationToken);
        var places = await users.LocationLabelsAsync(requests.Select(r => r.LocationId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var names = new Dictionary<Guid, string?>();
        foreach (var categoryId in requests.Select(r => r.CategoryId).Distinct())
        {
            try
            {
                names[categoryId] = (await audience.ServiceAsync(categoryId, cancellationToken))?.Name;
            }
            catch (DomainException)
            {
                names[categoryId] = null; // a service deactivated since: the request still reads
            }
        }

        return requests.Select(r =>
        {
            var isClient = r.ClientId == viewerId;
            var my = mine.GetValueOrDefault(r.Id);
            var chosen = selected.FirstOrDefault(s => s.RequestId == r.Id);
            Guid? prestation = chosen is not null && (isClient || my?.Id == chosen.Id) && born.TryGetValue(chosen.Id, out var p) ? p : null;
            return new RequestView(r.Id, r.Title, r.Description, r.CategoryId, names.GetValueOrDefault(r.CategoryId), r.LocationId,
                r.LocationId is { } l ? places.GetValueOrDefault(l) : null, r.Place, r.Deadline, r.Budget is { } b ? new Money(b, r.Currency) : null, r.Currency,
                r.Status, r.ExpiresAt, isClient ? r.RecipientCount : 0, counts.GetValueOrDefault(r.Id), r.MaxProposals,
                isClient ? RequestRoles.Client : RequestRoles.Provider, my?.Id, my?.Status, prestation, r.Version, r.CreatedAt, r.ModifiedAt);
        }).ToList();
    }

    public async Task<RequestView> ViewAsync(ServiceRequest request, Guid viewerId, CancellationToken cancellationToken) =>
        (await ViewAsync([request], viewerId, cancellationToken))[0];

    public async Task<IReadOnlyList<ProposalView>> ProposalsAsync(IReadOnlyList<Proposal> proposals, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proposals);
        if (proposals.Count == 0)
            return [];
        var requestIds = proposals.Select(p => p.RequestId).Distinct().ToList();
        var titles = await db.Requests.AsNoTracking().Where(r => requestIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Title, cancellationToken);
        var born = await prestations.ForProposalsAsync(proposals.Where(p => p.Status == ProposalStatus.Retenue).Select(p => p.Id).ToList(), cancellationToken);
        return proposals.Select(p => new ProposalView(p.Id, p.RequestId, titles.GetValueOrDefault(p.RequestId) ?? "", new Money(p.Price, p.Currency),
            p.Deposit is { } d ? new Money(d, p.Currency) : null, p.Delay, p.StartsAt, p.Conditions, p.Status, p.Reason,
            born.TryGetValue(p.Id, out var id) ? id : null, p.Version, p.CreatedAt, p.ModifiedAt, QuoteView.Of(p.QuoteLines, p.Currency))).ToList();
    }

    public async Task<ProposalView> ProposalAsync(Proposal proposal, CancellationToken cancellationToken) =>
        (await ProposalsAsync([proposal], cancellationToken))[0];
}

/// <summary>Notifications of voie B, with the request they concern.</summary>
public sealed class RequestNotifier(INotifier notifier, IUserDirectory users)
{
    public async Task NotifyAsync(IReadOnlyCollection<Guid> recipients, NotificationType type, string template, ServiceRequest request, string? reason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        ArgumentNullException.ThrowIfNull(request);
        if (recipients.Count == 0)
            return;
        var cards = await users.CardsAsync(recipients, cancellationToken);
        var values = new Dictionary<string, string> { ["title"] = request.Title, ["reason"] = reason ?? "" };
        foreach (var recipient in recipients)
        {
            var text = NotificationTexts.Render(template, cards.GetValueOrDefault(recipient)?.Language, values);
            notifier.Notify(new NotificationRequest(recipient, type, template, text, RequestId: request.Id));
        }
    }
}

/// <summary>Who may read or act on a request or a proposal.</summary>
public sealed class RequestAccess(IMatchingDb db, ICurrentUser current, IRequestAudience audience, ILocationDirectory locations, IProviderDirectory providers, IUserDirectory users)
{
    public async Task<ServiceRequest> OwnAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await db.Requests.SingleOrDefaultAsync(r => r.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        return request.ClientId == current.Id ? request : throw new DomainException("FORBIDDEN");
    }

    public async Task<LocationPoint?> PlaceAsync(ServiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.LocationId is { } l ? await locations.FindAsync(l, cancellationToken) : null;
    }

    public async Task<bool> IsEligibleAsync(ServiceRequest request, Guid providerId, CancellationToken cancellationToken) =>
        await audience.IsEligibleAsync(providerId, request.CategoryId, await PlaceAsync(request, cancellationToken),
            (await users.CardsAsync([request.ClientId], cancellationToken)).GetValueOrDefault(request.ClientId)?.CountryCode, cancellationToken);

    /// <summary>The caller's provider profile, active (PROFILE_NOT_FOUND, PROFILE_NOT_ACTIVE otherwise).</summary>
    public async Task<ProviderInfo> ActiveProviderAsync(CancellationToken cancellationToken)
    {
        var info = await providers.FindAsync(current.Id, cancellationToken) ?? throw new DomainException("PROFILE_NOT_FOUND");
        return info.Status == ProfileStatus.Actif ? info : throw new DomainException("PROFILE_NOT_ACTIVE");
    }

    /// <summary>A proposal of the caller (the provider who wrote it); 404 for anyone else.</summary>
    public async Task<(Proposal Proposal, ServiceRequest Request)> AuthoredAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        var proposal = await db.Proposals.SingleOrDefaultAsync(p => p.Id == proposalId, cancellationToken);
        if (proposal is null || proposal.ProviderId != current.Id)
            throw new DomainException("NOT_FOUND");
        return (proposal, await db.Requests.SingleAsync(r => r.Id == proposal.RequestId, cancellationToken));
    }

    /// <summary>A proposal received by the caller (the client of its request); 404 for anyone else.</summary>
    public async Task<(Proposal Proposal, ServiceRequest Request)> ReceivedAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        var proposal = await db.Proposals.SingleOrDefaultAsync(p => p.Id == proposalId, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var request = await db.Requests.SingleAsync(r => r.Id == proposal.RequestId, cancellationToken);
        return request.ClientId == current.Id ? (proposal, request) : throw new DomainException("NOT_FOUND");
    }
}

public sealed record CreateRequestRequest(Guid? CategoryId, Guid? LocationId, RequestPlace? Place, string? Title, string? Description, DateOnly? Deadline, MoneyInput? Budget, string? Currency);

public sealed class CreateRequestValidator : AbstractValidator<CreateRequestRequest>
{
    public CreateRequestValidator()
    {
        RuleFor(r => r.CategoryId).NotNull();
        RuleFor(r => r.Place).IsInEnum().When(r => r.Place is not null).WithErrorCode(FieldCodes.Invalid);
        RuleFor(r => r.Title).NotEmpty().MaximumLength(ServiceRequest.MaxTitleLength);
        RuleFor(r => r.Description).NotEmpty().MaximumLength(ServiceRequest.MaxDescriptionLength);
        RuleFor(r => r.Currency).Must(c => c is null || c.Length == 3).WithErrorCode(FieldCodes.Invalid);
        RuleFor(r => r.Budget!.Amount).NotNull().GreaterThan(0).When(r => r.Budget is not null).WithErrorCode(FieldCodes.OutOfRange).OverridePropertyName("budget");
    }
}

/// <summary>
/// EP-038: POST /requests. A client publishes a need for one service (an active leaf category). It is sent to the
/// active providers of the service whose coverage contains its place; their number is returned (D07). Each client
/// keeps at most maxDemandesOuvertesParClient open requests. An Idempotency-Key is required.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/requests")]
public sealed class CreateRequestEndpoint(
    IMatchingDb db, TimeProvider clock, ICurrentUser current, IRequestAudience audience, ILocationDirectory locations, IPlatformParameters parameters,
    RequestNotifier notifier, IUserDirectory users) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    [Idempotent]
    public async Task<IActionResult> Post(CreateRequestRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var service = await audience.ServiceAsync(request.CategoryId!.Value, cancellationToken) ?? throw DomainException.Invalid("categoryId");
        LocationPoint? place = null;
        if (request.LocationId is { } locationId)
            place = await locations.FindAsync(locationId, cancellationToken) ?? throw DomainException.Invalid("locationId");
        var currency = request.Budget?.Currency ?? request.Currency ?? throw DomainException.Invalid("currency", FieldCodes.Required);
        if (request.Currency is { } c && !string.Equals(c, currency, StringComparison.OrdinalIgnoreCase))
            throw DomainException.Invalid("currency");

        var now = clock.GetUtcNow();
        var max = await parameters.GetIntAsync(ParameterKeys.MaxOpenRequestsPerClient, cancellationToken);
        if (await db.Requests.CountAsync(r => r.ClientId == current.Id && r.Status == RequestStatus.Ouverte && r.ExpiresAt > now, cancellationToken) >= max)
            throw new DomainException("TOO_MANY_OPEN_REQUESTS");

        var country = (await users.CardsAsync([current.Id], cancellationToken)).GetValueOrDefault(current.Id)?.CountryCode;
        var recipients = (await audience.EligibleProvidersAsync(service.Id, place, country, cancellationToken)).Where(id => id != current.Id).ToList();
        var hours = await parameters.GetIntAsync(ParameterKeys.RequestDurationHours, cancellationToken);
        var cap = await parameters.GetIntAsync(ParameterKeys.MaxProposalsPerRequest, cancellationToken);
        var created = new ServiceRequest(clock, current.Id, service.Id, request.LocationId, request.Title!, request.Description!, request.Deadline,
            request.Budget?.Amount, currency, now + TimeSpan.FromHours(hours), cap, recipients.Count, request.Place);
        db.Requests.Add(created);
        await notifier.NotifyAsync(recipients, NotificationType.NouvelleDemande, "request.new", created, null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new RequestCreatedView(created.Id, recipients.Count));
    }
}

public sealed record ExtendRequestRequest(int? Hours);

/// <summary>EP-039 to EP-042 and EP-048, on the client's side; EP-040 also for an eligible provider or a supervisor.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/requests")]
public sealed class RequestsEndpoint(
    IMatchingDb db, TimeProvider clock, ICurrentUser current, RequestAccess access, RequestViewer viewer, RequestNotifier notifier,
    IPlatformParameters parameters, IProviderDirectory providers) : ControllerBase
{
    /// <summary>EP-039: the caller's requests, newest first.</summary>
    [HttpGet("mine")]
    public async Task<CursorPage<RequestView>> Mine(RequestStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var (offset, take) = Paging.Read(limit, cursor);
        var query = db.Requests.AsNoTracking().Where(r => r.ClientId == current.Id);
        if (status is { } s)
            query = query.Where(r => r.Status == s);
        var page = await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Skip(offset).Take(take + 1).ToListAsync(cancellationToken);
        return Paging.Page(await viewer.ViewAsync(page.Take(take).ToList(), current.Id, cancellationToken), page.Count > take, offset, take);
    }

    /// <summary>EP-040: the author, a provider who may see it (eligible, or who already proposed), or a supervisor.</summary>
    [HttpGet("{id:guid}")]
    public async Task<RequestView> Get(Guid id, CancellationToken cancellationToken)
    {
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (request.ClientId != current.Id
            && !await db.Proposals.AnyAsync(p => p.RequestId == id && p.ProviderId == current.Id, cancellationToken)
            && !await access.IsEligibleAsync(request, current.Id, cancellationToken)
            && !(await current.GetPermissionsAsync(cancellationToken)).Contains(RequestRoles.Supervise))
            throw new DomainException("FORBIDDEN");
        return await viewer.ViewAsync(request, current.Id, cancellationToken);
    }

    /// <summary>EP-041: more time to receive proposals (1 to dureeDemande hours).</summary>
    [HttpPost("{id:guid}/extend")]
    public async Task<RequestView> Extend(Guid id, ExtendRequestRequest request, CancellationToken cancellationToken)
    {
        var own = await access.OwnAsync(id, cancellationToken);
        var max = await parameters.GetIntAsync(ParameterKeys.RequestDurationHours, cancellationToken);
        own.Extend(clock, request?.Hours ?? 0, max);
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ViewAsync(own, current.Id, cancellationToken);
    }

    /// <summary>EP-042: the client closes the request; the active proposals are not selected and their authors are told.</summary>
    [HttpPost("{id:guid}/close")]
    public async Task<RequestView> Close(Guid id, CancellationToken cancellationToken)
    {
        var own = await access.OwnAsync(id, cancellationToken);
        own.Close(clock);
        var active = await db.Proposals.Where(p => p.RequestId == id && p.Status == ProposalStatus.Active).ToListAsync(cancellationToken);
        foreach (var p in active)
            p.SetAside(clock, bySelection: false);
        await notifier.NotifyAsync(active.Select(p => p.ProviderId).ToList(), NotificationType.PropositionNonRetenue, "proposal.request-closed", own, null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ViewAsync(own, current.Id, cancellationToken);
    }

    /// <summary>EP-048: the proposals received, to compare; by price (default) or by the provider's rating. Withdrawn ones are left out.</summary>
    [HttpGet("{id:guid}/proposals")]
    public async Task<CursorPage<ReceivedProposalView>> Proposals(Guid id, string? sort, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        await access.OwnAsync(id, cancellationToken);
        var (offset, take) = Paging.Read(limit, cursor);
        var all = await db.Proposals.AsNoTracking().Where(p => p.RequestId == id && p.Status != ProposalStatus.Retiree).ToListAsync(cancellationToken);
        var cards = await providers.CardsAsync(all.Select(p => p.ProviderId).Distinct().ToList(), cancellationToken);
        IEnumerable<Proposal> ordered = sort switch
        {
            "rating" => all.OrderByDescending(p => cards.GetValueOrDefault(p.ProviderId)?.Rating ?? 0m).ThenBy(p => p.Price),
            null or "" or "price" => all.OrderBy(p => p.Price),
            _ => throw DomainException.Invalid("sort"),
        };
        // Active first: the ones still to decide.
        var page = ordered.Where(p => p.Status == ProposalStatus.Active).Concat(ordered.Where(p => p.Status != ProposalStatus.Active)).Skip(offset).Take(take + 1).ToList();
        var views = await viewer.ProposalsAsync(page.Take(take).ToList(), cancellationToken);
        var items = views.Select(v =>
        {
            var providerId = page.Single(p => p.Id == v.Id).ProviderId;
            var card = cards.GetValueOrDefault(providerId);
            return new ReceivedProposalView(v, card is null ? null : new ProposerView(card.Id, card.BusinessName, card.Level, card.Rating, card.ReviewCount, card.City, card.Quartier));
        }).ToList();
        return Paging.Page(items, page.Count > take, offset, take);
    }
}

/// <summary>EP-043: GET /requests/feed. The open requests of the provider's services that their coverage reaches (computed when read).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/requests")]
public sealed class RequestFeedEndpoint(
    IMatchingDb db, TimeProvider clock, ICurrentUser current, RequestAccess access, RequestViewer viewer, IRequestAudience audience,
    IProviderDirectory providers, ILocationDirectory locations, IUserDirectory users) : ControllerBase
{
    /// <summary>Open requests read at most per page of the feed (V1 scale, as the search, D70).</summary>
    private const int MaxCandidates = 500;

    [HttpGet("feed")]
    public async Task<CursorPage<RequestFeedItemView>> Get(Guid? categoryId, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        await access.ActiveProviderAsync(cancellationToken);
        var (offset, take) = Paging.Read(limit, cursor);
        var services = await audience.ServicesOfAsync(current.Id, cancellationToken);
        if (categoryId is { } only)
            services = services.Where(s => s == only).ToList();
        var now = clock.GetUtcNow();
        var candidates = await db.Requests.AsNoTracking()
            .Where(r => services.Contains(r.CategoryId) && r.Status == RequestStatus.Ouverte && r.ExpiresAt > now && r.ClientId != current.Id)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(MaxCandidates).ToListAsync(cancellationToken);
        var card = (await providers.CardsAsync([current.Id], cancellationToken))[current.Id];
        var points = new Dictionary<Guid, LocationPoint?>();
        foreach (var l in candidates.Select(r => r.LocationId).OfType<Guid>().Distinct())
            points[l] = await locations.FindAsync(l, cancellationToken);
        var clients = await users.CardsAsync(candidates.Where(r => r.LocationId is null).Select(r => r.ClientId).Distinct().ToList(), cancellationToken);
        var visible = candidates.Where(r => audience.Covers(card, r.LocationId is { } l ? points.GetValueOrDefault(l) : null,
            clients.GetValueOrDefault(r.ClientId)?.CountryCode)).ToList();
        var page = visible.Skip(offset).Take(take + 1).ToList();
        var views = await viewer.ViewAsync(page.Take(take).ToList(), current.Id, cancellationToken);
        return Paging.Page(views.Select(v => new RequestFeedItemView(v, v.ProposalCount, v.MaxProposals)).ToList(), page.Count > take, offset, take);
    }
}

public sealed record ProposalRequest(
    MoneyInput? Price, MoneyInput? Deposit, string? Delay, DateTimeOffset? StartDate, string? Conditions, string? Currency,
    IReadOnlyList<QuoteLineInput>? Quote = null);

public sealed class ProposalRequestValidator : AbstractValidator<ProposalRequest>
{
    public ProposalRequestValidator()
    {
        RuleFor(r => r.Delay).MaximumLength(Proposal.MaxDelayLength);
        RuleFor(r => r.Conditions).MaximumLength(Proposal.MaxConditionsLength);
    }
}

public sealed record RejectProposalRequest(string? Reason);

/// <summary>
/// EP-044 to EP-047, EP-049 and EP-050: the life of a proposal. The cap of active proposals is checked on the
/// request's version (two proposals sent at once: the second gets VERSION_CONFLICT and can send again).
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase)]
public sealed class ProposalsEndpoint(
    IMatchingDb db, TimeProvider clock, ICurrentUser current, RequestAccess access, RequestViewer viewer, RequestNotifier notifier,
    ICommissionGate commissions, IPrestationOpener prestations, IUserDirectory users) : ControllerBase
{
    /// <summary>EP-044: an eligible provider answers once (ALREADY_PROPOSED), not to their own request (OWN_REQUEST).</summary>
    [HttpPost("requests/{id:guid}/proposals")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    [Idempotent]
    public async Task<IActionResult> Propose(Guid id, ProposalRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var request = await db.Requests.SingleOrDefaultAsync(r => r.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (request.ClientId == current.Id)
            throw new DomainException("OWN_REQUEST");
        await access.ActiveProviderAsync(cancellationToken);
        if (!await access.IsEligibleAsync(request, current.Id, cancellationToken))
            throw new DomainException("NOT_ELIGIBLE");
        request.EnsureOpen(clock);
        if (await db.Proposals.AnyAsync(p => p.RequestId == id && p.ProviderId == current.Id, cancellationToken))
            throw new DomainException("ALREADY_PROPOSED");
        if (await commissions.HasUnpaidDueCommissionAsync(current.Id, cancellationToken))
            throw new DomainException("COMMISSION_UNPAID");

        var proposal = new Proposal(clock, request.Id, current.Id, request.Currency, Terms(body, request.Currency, null));
        request.TakePlace(clock);
        db.Proposals.Add(proposal);
        await notifier.NotifyAsync([request.ClientId], NotificationType.NouvelleProposition, "proposal.new", request, null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await viewer.ProposalAsync(proposal, cancellationToken));
    }

    /// <summary>EP-045: the author changes an active proposal while the request is open.</summary>
    [HttpPatch("proposals/{id:guid}")]
    public async Task<ProposalView> Update(Guid id, ProposalRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var (proposal, request) = await access.AuthoredAsync(id, cancellationToken);
        proposal.EnsureActive();
        request.EnsureOpen(clock);
        proposal.Update(clock, Terms(body, request.Currency, proposal));
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ProposalAsync(proposal, cancellationToken);
    }

    /// <summary>EP-046: the author withdraws it before the choice; its place is free again.</summary>
    [HttpPost("proposals/{id:guid}/withdraw")]
    public async Task<ProposalView> Withdraw(Guid id, CancellationToken cancellationToken)
    {
        var (proposal, request) = await access.AuthoredAsync(id, cancellationToken);
        proposal.Withdraw(clock);
        request.FreePlace(clock);
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ProposalAsync(proposal, cancellationToken);
    }

    /// <summary>EP-047: the provider's proposals, newest first.</summary>
    [HttpGet("proposals/mine")]
    public async Task<CursorPage<ProposalView>> Mine(ProposalStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var (offset, take) = Paging.Read(limit, cursor);
        var query = db.Proposals.AsNoTracking().Where(p => p.ProviderId == current.Id);
        if (status is { } s)
            query = query.Where(p => p.Status == s);
        var page = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Skip(offset).Take(take + 1).ToListAsync(cancellationToken);
        return Paging.Page(await viewer.ProposalsAsync(page.Take(take).ToList(), cancellationToken), page.Count > take, offset, take);
    }

    /// <summary>EP-049: the client refuses one proposal (reason optional); its author is told, its place is free again.</summary>
    [HttpPost("proposals/{id:guid}/reject")]
    public async Task<ProposalView> Reject(Guid id, RejectProposalRequest? body, CancellationToken cancellationToken)
    {
        var (proposal, request) = await access.ReceivedAsync(id, cancellationToken);
        proposal.Reject(clock, body?.Reason);
        if (request.Status == RequestStatus.Ouverte)
            request.FreePlace(clock);
        await notifier.NotifyAsync([proposal.ProviderId], NotificationType.PropositionNonRetenue, "proposal.rejected", request, proposal.Reason, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ProposalAsync(proposal, cancellationToken);
    }

    /// <summary>
    /// EP-050: the client selects one proposal: the prestation is born scheduled with its terms (the proposal is the
    /// agreement), the request is assigned and the other active proposals are not selected. Idempotency-Key required.
    /// </summary>
    [HttpPost("proposals/{id:guid}/select")]
    [Idempotent]
    public async Task<IActionResult> Select(Guid id, CancellationToken cancellationToken)
    {
        var (proposal, request) = await access.ReceivedAsync(id, cancellationToken);
        proposal.EnsureActive();
        request.Assign(clock);
        proposal.Select(clock);
        var others = await db.Proposals.Where(p => p.RequestId == request.Id && p.Id != proposal.Id && p.Status == ProposalStatus.Active).ToListAsync(cancellationToken);
        foreach (var other in others)
            other.SetAside(clock, bySelection: true);

        var place = request.LocationId is { } l ? (await users.LocationLabelsAsync([l], cancellationToken)).GetValueOrDefault(l) : null;
        var prestationId = await prestations.OpenFromProposalAsync(new ProposalAgreement(
            proposal.Id, request.ClientId, proposal.ProviderId, request.Title, proposal.Conditions ?? request.Description,
            new Money(proposal.Price, proposal.Currency), proposal.Deposit, proposal.Delay, proposal.StartsAt,
            request.LocationId is null ? Modality.ADistance : Modality.ADomicile, place, proposal.QuoteLines), current.Id, cancellationToken);

        await notifier.NotifyAsync([proposal.ProviderId], NotificationType.PropositionRetenue, "proposal.selected", request, null, cancellationToken);
        await notifier.NotifyAsync(others.Select(o => o.ProviderId).ToList(), NotificationType.PropositionNonRetenue, "proposal.not-selected", request, null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await prestations.ViewAsync(prestationId, current.Id, cancellationToken));
    }

    private static ProposalTerms Terms(ProposalRequest body, string currency, Proposal? current)
    {
        foreach (var (field, money) in new[] { ("price", body.Price), ("deposit", body.Deposit) })
        {
            if (money is { Currency: { Length: > 0 } } m && !string.Equals(m.Currency, currency, StringComparison.OrdinalIgnoreCase))
                throw DomainException.Invalid(field, FieldCodes.NotAllowed);
        }

        if (body.Currency is { } c && !string.Equals(c, currency, StringComparison.OrdinalIgnoreCase))
            throw DomainException.Invalid("currency", FieldCodes.NotAllowed);
        var price = body.Price?.Amount ?? current?.Price ?? throw DomainException.Invalid("price", FieldCodes.Required);
        // PATCH: a field left out keeps its value (the deposit is removed by sending an amount of 0).
        long? deposit = body.Deposit is { } d ? (d.Amount is null or 0 ? null : d.Amount) : current?.Deposit;
        // The quote is replaced as a whole; an empty list removes it.
        return new ProposalTerms(price, deposit, body.Delay ?? current?.Delay, body.StartDate ?? current?.StartsAt, body.Conditions ?? current?.Conditions,
            QuoteInputs.Lines(body.Quote, currency) ?? current?.QuoteLines);
    }
}

/// <summary>Implements <see cref="IProposalOrigin"/>: a prestation of voie B revoked before its start reopens its request (section 2).</summary>
public sealed class ProposalOrigin(IMatchingDb db, TimeProvider clock, RequestNotifier notifier) : IProposalOrigin
{
    public async Task RevokedBeforeStartAsync(Guid proposalId, CancellationToken cancellationToken = default)
    {
        var proposal = await db.Proposals.SingleOrDefaultAsync(p => p.Id == proposalId, cancellationToken);
        if (proposal is null || proposal.Status != ProposalStatus.Retenue)
            return;
        var request = await db.Requests.SingleAsync(r => r.Id == proposal.RequestId, cancellationToken);
        proposal.Drop(clock);
        var setAside = await db.Proposals.Where(p => p.RequestId == request.Id && p.Status == ProposalStatus.NonRetenue && p.SetAsideBySelection)
            .ToListAsync(cancellationToken);
        if (clock.GetUtcNow() >= request.ExpiresAt)
            return;
        var back = setAside.Where(p => p.Reactivate(clock)).ToList();
        request.Reopen(clock, back.Count);
        await notifier.NotifyAsync(back.Select(p => p.ProviderId).ToList(), NotificationType.NouvelleDemande, "request.reopened", request, null, cancellationToken);
    }
}

/// <summary>Scheduled task (« ExpirerDemandes »): an open request past its date expires; its active proposals are not selected.</summary>
public sealed class ExpireRequestsTask(IMatchingDb db, TimeProvider clock) : Platform.Scheduling.IScheduledTask
{
    public string Name => "requests.expiration";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.Requests.Where(r => r.Status == RequestStatus.Ouverte && r.ExpiresAt <= now).OrderBy(r => r.ExpiresAt).Take(200).ToListAsync(cancellationToken);
        var ids = due.Select(r => r.Id).ToList();
        foreach (var p in await db.Proposals.Where(p => ids.Contains(p.RequestId) && p.Status == ProposalStatus.Active).ToListAsync(cancellationToken))
            p.SetAside(clock, bySelection: false);
        var count = due.Count(r => r.Expire(clock));
        await db.SaveChangesAsync(cancellationToken);
        return count;
    }
}

/// <summary>Offset cursors, as the other lists (contract, « Tri et curseur »).</summary>
public static class Paging
{
    public static (int Offset, int Take) Read(int? limit, string? cursor)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var offset = 0;
        if (cursor is not null && (!Cursor.TryDecode(cursor, out var raw) || !int.TryParse(raw, CultureInfo.InvariantCulture, out offset) || offset < 0))
            throw DomainException.Invalid("cursor");
        return (offset, take);
    }

    public static CursorPage<T> Page<T>(IReadOnlyList<T> items, bool more, int offset, int take) =>
        new(items, more ? Cursor.Encode((offset + take).ToString(CultureInfo.InvariantCulture)) : null);
}
