using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Offers;

public static class OfferPermissions
{
    public const string Review = "offers.review";
}

/// <summary>An offer waiting for review, with its provider (no contact detail).</summary>
public sealed record ReviewOfferView(OfferView Offer, ProviderSummaryView Provider);

/// <summary>EP-086: GET /admin/offers (offers.review). Offers of providers covering the whole country (D58), oldest first.</summary>
[ApiController]
[RequirePermission(OfferPermissions.Review)]
[Route(Policies.ApiBase + "/admin/offers")]
public sealed class ListOffersToReviewEndpoint(ICatalogDb db, OfferPhotos photos, IProviderDirectory providers) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<ReviewOfferView>> Get(OfferStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var wanted = status ?? OfferStatus.EnVerification;
        var query = db.Offers.AsNoTracking().Include(o => o.Items).Include(o => o.Attributes).Where(o => o.Status == wanted);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var after))
                throw DomainException.Invalid("cursor");
            query = query.Where(o => o.Id.CompareTo(after) > 0);
        }

        var offers = await query.OrderBy(o => o.Id).Take(take + 1).ToListAsync(cancellationToken);
        var cards = await providers.CardsAsync(offers.Select(o => o.ProviderId).Distinct().ToList(), cancellationToken);
        var views = new List<ReviewOfferView>();
        foreach (var offer in offers)
            if (cards.TryGetValue(offer.ProviderId, out var card))
                views.Add(new ReviewOfferView(await OfferViews.OwnerAsync(db, photos, offer, cancellationToken), ProviderSummaryView.Of(card)));
        return CursorPage.From(views, take, v => v.Offer.Id.ToString());
    }
}

/// <summary>EP-087: POST /admin/offers/{id}/approve (offers.review). EnVerification to Publiee.</summary>
[ApiController]
[RequirePermission(OfferPermissions.Review)]
[Route(Policies.ApiBase + "/admin/offers")]
public sealed class ApproveOfferEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, ICurrentUser current, IActionLog actionLog) : ControllerBase
{
    [HttpPost("{id:guid}/approve")]
    public async Task<OfferView> Post(Guid id, CancellationToken cancellationToken)
    {
        var offer = await db.Offers.Include(o => o.Items).Include(o => o.Attributes).SingleOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        offer.Approve(clock);
        actionLog.Record(new ActionRecord(current.Id, "offers.approve", "offer", offer.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return await OfferViews.OwnerAsync(db, photos, offer, cancellationToken);
    }
}

public sealed record RejectOfferRequest(string Reason);

public sealed class RejectOfferValidator : AbstractValidator<RejectOfferRequest>
{
    public RejectOfferValidator() => RuleFor(r => r.Reason).NotEmpty().MaximumLength(Offer.MaxRejectionLength);
}

/// <summary>EP-088: POST /admin/offers/{id}/reject (offers.review). Back to Brouillon with the reason.</summary>
[ApiController]
[RequirePermission(OfferPermissions.Review)]
[Route(Policies.ApiBase + "/admin/offers")]
public sealed class RejectOfferEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, ICurrentUser current, IActionLog actionLog) : ControllerBase
{
    [HttpPost("{id:guid}/reject")]
    public async Task<OfferView> Post(Guid id, RejectOfferRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var offer = await db.Offers.Include(o => o.Items).Include(o => o.Attributes).SingleOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        offer.Reject(clock, request.Reason);
        actionLog.Record(new ActionRecord(current.Id, "offers.reject", "offer", offer.Id.ToString(),
            JsonSerializer.Serialize(new { reason = offer.RejectionReason })));
        await db.SaveChangesAsync(cancellationToken);
        return await OfferViews.OwnerAsync(db, photos, offer, cancellationToken);
    }
}
