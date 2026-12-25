using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Offers;

#pragma warning disable CA1707
/// <summary>Sort of EP-035 (contract, "Tri et curseur"): the direction is fixed.</summary>
public enum OfferSort { distance, rating, price }
#pragma warning restore CA1707

/// <summary>
/// The rule « offre valable » (contract, "Visibilité"), written once and used by the search, the offer page,
/// the public profile and, later, the orders: published, in an active category whose parents are active, by an
/// active provider; a good also needs an available article. A free slot is not required: the order carries
/// the wished time (state machine, creation of an order), see D70.
/// </summary>
public sealed class OfferAvailability(ICatalogDb db, IProviderDirectory providers)
{
    public async Task<HashSet<Guid>> VisibleCategoriesAsync(CancellationToken cancellationToken)
    {
        var all = await db.Categories.AsNoTracking().Select(c => new { c.Id, c.ParentId, c.Active }).ToListAsync(cancellationToken);
        var byId = all.ToDictionary(c => c.Id);
        bool Visible(Guid id)
        {
            for (Guid? current = id; current is { } c; current = byId[c].ParentId)
                if (!byId.TryGetValue(c, out var node) || !node.Active)
                    return false;
            return true;
        }

        return all.Where(c => Visible(c.Id)).Select(c => c.Id).ToHashSet();
    }

    /// <summary>The catalogue side of the rule, as a query; the provider side is checked on the cards.</summary>
    public static IQueryable<Offer> Published(IQueryable<Offer> offers, IReadOnlyCollection<Guid> categoryIds) =>
        offers.Where(o => o.Status == OfferStatus.Publiee && categoryIds.Contains(o.CategoryId)
            && (o.Type == OfferType.Service || o.Items.Any(i => i.Available)));

    public async Task<bool> IsAvailableAsync(Offer offer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (offer.Status != OfferStatus.Publiee || (offer.IsGood && !offer.Items.Any(i => i.Available)))
            return false;
        if (!(await VisibleCategoriesAsync(cancellationToken)).Contains(offer.CategoryId))
            return false;
        var card = (await providers.CardsAsync([offer.ProviderId], cancellationToken)).GetValueOrDefault(offer.ProviderId);
        return card?.Status == ProfileStatus.Actif;
    }

    /// <summary>Every category under <paramref name="root"/>, itself included.</summary>
    public async Task<HashSet<Guid>> SubtreeAsync(Guid root, CancellationToken cancellationToken)
    {
        var all = await db.Categories.AsNoTracking().Select(c => new { c.Id, c.ParentId }).ToListAsync(cancellationToken);
        var children = all.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value, c => c.Id);
        var result = new HashSet<Guid>();
        var stack = new Stack<Guid>([root]);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (result.Add(id))
                foreach (var child in children[id])
                    stack.Push(child);
        }

        return result;
    }
}

/// <summary>Coverage of a provider (CouvertureMode) and distances, for the search.</summary>
public static class Coverage
{
    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2) => CoverageRule.DistanceKm(lat1, lng1, lat2, lng2);

    /// <summary>
    /// True when the provider works at the client's place. A remote offer (ADistance) is reachable from the whole country (D58);
    /// otherwise the shared rule of <see cref="CoverageRule"/> applies (D70).
    /// </summary>
    public static bool Covers(ProviderCard provider, Modality modality, LocationPoint? place, double? distanceKm)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (modality == Modality.ADistance)
            return place is null || provider.Point is null || place.CountryCode == provider.Point.CountryCode;
        return CoverageRule.Covers(provider.Point, provider.CoverageMode, provider.RadiusKm, place, distanceKm);
    }
}

/// <summary>The optional <c>countryCode</c> of the search and of the map (D92).</summary>
public static class CountryFilter
{
    public static string? Of(string? countryCode) => string.IsNullOrWhiteSpace(countryCode) ? null : countryCode.Trim().ToUpperInvariant();

    public static bool Matches(string? country, ProviderCard provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return country is null || provider.Point is null || provider.Point.CountryCode == country;
    }
}

/// <summary>
/// EP-035: GET /offers. Public. Only offers « valables »; with a reference place (locationId, or lat and lng)
/// the provider's coverage is applied unless coverageOnly=false, and the distance is given. Without a sort,
/// by distance when there is a place, otherwise the newest first. The cursor is opaque and only valid for the
/// same query (contract, "Tri et curseur").
/// </summary>
[ApiController]
[Route(Policies.ApiBase + "/offers")]
public sealed class SearchOffersEndpoint(ICatalogDb db, OfferPhotos photos, OfferAvailability availability, IProviderDirectory providers, ILocationDirectory locations) : ControllerBase
{
    /// <summary>Candidates read at most per search (V1 scale; beyond, a geographic index, see D70).</summary>
    private const int MaxCandidates = 2000;

    [HttpGet]
    public async Task<CursorPage<OfferSearchItemView>> Get(
        string? q, Guid? categoryId, Guid? locationId, double? lat, double? lng, bool? coverageOnly, string? countryCode,
        long? priceMin, long? priceMax, OfferSort? sort, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var offset = 0;
        if (cursor is not null && (!Cursor.TryDecode(cursor, out var payload)
            || !int.TryParse(payload, NumberStyles.None, CultureInfo.InvariantCulture, out offset)))
            throw DomainException.Invalid("cursor");
        if ((lat is null) != (lng is null) || lat is < -90 or > 90 || lng is < -180 or > 180)
            throw DomainException.Invalid(lat is null ? "lat" : "lng");
        if (priceMin is < 0 || priceMax is < 0 || (priceMin is { } min && priceMax is { } max && min > max))
            throw DomainException.Invalid("priceMin", FieldCodes.OutOfRange);

        LocationPoint? place = null;
        if (locationId is { } lid)
            place = await locations.FindAsync(lid, cancellationToken) ?? throw DomainException.Invalid("locationId");
        var reference = place is not null ? (place.Latitude, place.Longitude) : lat is { } la && lng is { } ln ? (la, ln) : ((double, double)?)null;

        // One country at a time (D58, D92): the one of the place, else the one asked for.
        var country = place?.CountryCode ?? CountryFilter.Of(countryCode);

        var categories = await availability.VisibleCategoriesAsync(cancellationToken);
        if (categoryId is { } cid)
            categories.IntersectWith(await availability.SubtreeAsync(cid, cancellationToken));

        var query = OfferAvailability.Published(db.Offers.AsNoTracking().Include(o => o.Items), categories);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().ToLowerInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower() ... LIKE, the provider escapes the pattern
            query = query.Where(o => o.Title.ToLower().Contains(text) || o.Description.ToLower().Contains(text));
#pragma warning restore CA1304, CA1311, CA1862
        }

        if (priceMin is { } pmin)
            query = query.Where(o => o.PriceAmount != null && o.PriceAmount >= pmin);
        if (priceMax is { } pmax)
            query = query.Where(o => o.PriceAmount != null && o.PriceAmount <= pmax);

        var offers = await query.OrderByDescending(o => o.PublishedAt).ThenByDescending(o => o.Id).Take(MaxCandidates).ToListAsync(cancellationToken);
        var cards = await providers.CardsAsync(offers.Select(o => o.ProviderId).Distinct().ToList(), cancellationToken);
        var names = await OfferViews.CategoryNamesAsync(db, offers.Select(o => o.CategoryId), cancellationToken);

        var applyCoverage = coverageOnly ?? true;
        var hits = new List<(Offer Offer, ProviderCard Provider, double? Distance)>();
        foreach (var offer in offers)
        {
            if (!cards.TryGetValue(offer.ProviderId, out var card) || card.Status != ProfileStatus.Actif)
                continue;
            if (!CountryFilter.Matches(country, card))
                continue;
            double? DistanceTo(LocationPoint? point) =>
                reference is { } r && point is { } p ? Math.Round(Coverage.DistanceKm(r.Item1, r.Item2, p.Latitude, p.Longitude), 1) : null;
            if (reference is not null && applyCoverage && !Coverage.Covers(card, offer.Modality, place, DistanceTo(card.Point)))
                continue;
            var distance = DistanceTo(card.PublicPoint); // shown: never from a home's quarter (D92)
            hits.Add((offer, card, distance));
        }

        IEnumerable<(Offer Offer, ProviderCard Provider, double? Distance)> sorted = (sort ?? (reference is null ? null : OfferSort.distance)) switch
        {
            OfferSort.distance => hits.OrderBy(h => h.Distance ?? double.MaxValue).ThenBy(h => h.Offer.Id),
            OfferSort.price => hits.OrderBy(h => h.Offer.PriceAmount ?? long.MaxValue).ThenBy(h => h.Offer.Id),
            // Best rated first; providers without a review come last.
            OfferSort.rating => hits.OrderByDescending(h => h.Provider.Rating ?? 0m).ThenByDescending(h => h.Provider.ReviewCount).ThenBy(h => h.Offer.Id),
            _ => hits, // newest first, as read
        };

        var page = sorted.Skip(offset).Take(take + 1).ToList();
        var items = page.Take(take)
            .Select(h => new OfferSearchItemView(photos.Summary(h.Offer, names.GetValueOrDefault(h.Offer.CategoryId)), ProviderSummaryView.Of(h.Provider) with { CompletionRate = null }, h.Distance))
            .ToList();
        var next = page.Count > take ? Cursor.Encode((offset + take).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<OfferSearchItemView>(items, next);
    }
}

/// <summary>
/// EP-037: GET /offers/{id}. Public for an offer « valable »; the owner also sees his drafts and the status.
/// Any other offer: 404, as if it did not exist.
/// </summary>
[ApiController]
[Route(Policies.ApiBase + "/offers")]
public sealed class OfferDetailEndpoint(ICatalogDb db, OfferPhotos photos, OfferAvailability availability, IProviderDirectory providers, ICurrentUser current, TimeProvider clock, ServNova.Platform.IPlatformParameters parameters) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<OfferDetailView> Get(Guid id, CancellationToken cancellationToken)
    {
        var offer = await db.Offers.AsNoTracking().Include(o => o.Items).Include(o => o.Attributes)
            .SingleOrDefaultAsync(o => o.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var owner = current.IsAuthenticated && current.Id == offer.ProviderId;
        if (!owner && !await availability.IsAvailableAsync(offer, cancellationToken))
            throw new DomainException("NOT_FOUND");

        var card = (await providers.CardsAsync([offer.ProviderId], cancellationToken)).GetValueOrDefault(offer.ProviderId)
            ?? throw new DomainException("NOT_FOUND");
        var categoryName = await db.Categories.Where(c => c.Id == offer.CategoryId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var slots = offer.IsGood
            ? []
            : await db.Slots.AsNoTracking().Where(s => s.ProviderId == offer.ProviderId && s.State == SlotState.Libre && s.Start > now)
                .OrderBy(s => s.Start).Take(50).Select(s => new SlotView(s.Id, s.Start, s.End)).ToListAsync(cancellationToken);

        var detail = new OfferDetailOffer(offer.Id, offer.Title, categoryName, offer.Type, offer.Modality, offer.PricingMode, offer.Price, photos.Cover(offer),
            offer.Description, photos.Gallery(offer), await OfferViews.AttributesAsync(db, offer, cancellationToken), offer.DeliveryFee, offer.HandoverModes,
            owner ? offer.Status : null,
            // Delivery by ServNova (lot 7, D78): the fee is a platform parameter, shown before ordering.
            offer.HandoverModes.Contains(HandoverMode.LivraisonPlateforme)
                ? new Money(await parameters.GetIntAsync(ServNova.Platform.ParameterKeys.DeliveryFeePerCity, cancellationToken), offer.Currency)
                : null);
        return new OfferDetailView(detail, ProviderSummaryView.Of(card),
            offer.Items.OrderBy(i => i.CreatedAt).Select(i => photos.Item(i, offer.Currency)).ToList(), slots);
    }
}

/// <summary>The published offers of a provider, for the public profile (EP-019, through <see cref="IProviderOffers"/>).</summary>
public sealed class ProviderOfferList(ICatalogDb db, OfferPhotos photos, OfferAvailability availability) : IProviderOffers
{
    public async Task<IReadOnlyList<object>> PublishedAsync(Guid providerId, CancellationToken cancellationToken)
    {
        var categories = await availability.VisibleCategoriesAsync(cancellationToken);
        var offers = await OfferAvailability.Published(db.Offers.AsNoTracking().Include(o => o.Items).Where(o => o.ProviderId == providerId), categories)
            .OrderByDescending(o => o.PublishedAt).Take(50).ToListAsync(cancellationToken);
        var names = await OfferViews.CategoryNamesAsync(db, offers.Select(o => o.CategoryId), cancellationToken);
        return offers.Select(o => (object)photos.Summary(o, names.GetValueOrDefault(o.CategoryId))).ToList();
    }
}

/// <summary>A category with a published offer, or one under review, is in use (D44).</summary>
public sealed class OfferCategoryUsage(ICatalogDb db) : Categories.ICategoryUsage
{
    public Task<bool> IsUsedAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken) =>
        db.Offers.AnyAsync(o => categoryIds.Contains(o.CategoryId) && (o.Status == OfferStatus.Publiee || o.Status == OfferStatus.EnVerification), cancellationToken);
}
