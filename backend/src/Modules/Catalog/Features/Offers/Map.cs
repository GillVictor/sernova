using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Offers;

/// <summary>A point at the level of the locality (quartier, or city without quartier), never an address.</summary>
public sealed record MapPoint(double Lat, double Lng);

/// <summary>EP-036 element: one marker per provider with at least one offer « valable » (F19, D80).</summary>
public sealed record MapPinView(
    Guid ProviderId, string BusinessName, VerificationLevel Level, decimal? Rating, int ReviewCount,
    string? City, string? Quartier, MapPoint QuartierPoint, int OfferCount);

/// <summary>
/// EP-036: GET /offers/map?bbox=minLng,minLat,maxLng,maxLat[&amp;categoryId]. Public. The providers of the
/// offers « valables » (same rule as the search), placed at their declared locality: the point of the quartier,
/// or of the city when they gave none (D80) or work from home (D92). The precise address never leaves the server (contract,
/// "Confidentialité"). Without a reference place, the coverage cannot be applied: coverageOnly has no effect.
/// </summary>
[ApiController]
[Route(Policies.ApiBase + "/offers/map")]
public sealed class OfferMapEndpoint(ICatalogDb db, OfferAvailability availability, IProviderDirectory providers) : ControllerBase
{
    /// <summary>Markers returned at most (V1 scale, as the candidates of the search).</summary>
    public const int MaxPins = 500;

    [HttpGet]
    public async Task<IReadOnlyList<MapPinView>> Get(string? bbox, Guid? categoryId, bool? coverageOnly, CancellationToken cancellationToken)
    {
        _ = coverageOnly;
        var box = BoundingBox.Parse(bbox);
        var categories = await availability.VisibleCategoriesAsync(cancellationToken);
        if (categoryId is { } cid)
            categories.IntersectWith(await availability.SubtreeAsync(cid, cancellationToken));

        var counts = await OfferAvailability.Published(db.Offers.AsNoTracking(), categories)
            .GroupBy(o => o.ProviderId)
            .Select(g => new { ProviderId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var cards = await providers.CardsAsync(counts.Select(c => c.ProviderId).ToList(), cancellationToken);

        return counts
            .Select(c => (Count: c.Count, Card: cards.GetValueOrDefault(c.ProviderId)))
            .Where(x => x.Card is { Status: ProfileStatus.Actif, PublicPoint: { } p } && box.Contains(p.Latitude, p.Longitude))
            .Select(x => new MapPinView(x.Card!.Id, x.Card.BusinessName, x.Card.Level, x.Card.Rating, x.Card.ReviewCount, x.Card.City, x.Card.Quartier,
                new MapPoint(x.Card.PublicPoint!.Latitude, x.Card.PublicPoint.Longitude), x.Count))
            .OrderByDescending(p => p.OfferCount).ThenBy(p => p.ProviderId)
            .Take(MaxPins)
            .ToList();
    }
}

/// <summary>A bbox as in GeoJSON: "minLng,minLat,maxLng,maxLat", in degrees.</summary>
public readonly record struct BoundingBox(double MinLng, double MinLat, double MaxLng, double MaxLat)
{
    public static BoundingBox Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw DomainException.Invalid("bbox", FieldCodes.Required);
        var parts = value.Split(',');
        var numbers = new double[4];
        if (parts.Length != 4 || !parts.Select((p, i) => double.TryParse(p.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i])).All(ok => ok))
            throw DomainException.Invalid("bbox");
        var box = new BoundingBox(numbers[0], numbers[1], numbers[2], numbers[3]);
        if (box.MinLng is < -180 or > 180 || box.MaxLng is < -180 or > 180 || box.MinLat is < -90 or > 90 || box.MaxLat is < -90 or > 90
            || box.MinLng >= box.MaxLng || box.MinLat >= box.MaxLat)
            throw DomainException.Invalid("bbox", FieldCodes.OutOfRange);
        return box;
    }

    public bool Contains(double lat, double lng) => lat >= MinLat && lat <= MaxLat && lng >= MinLng && lng <= MaxLng;
}
