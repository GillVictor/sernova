using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.Platform.Files;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Offers;

/// <summary>An amount sent by a client (contract, "Montants en entrée"): <c>{amount, currency}</c>.</summary>
public sealed record MoneyInput(long? Amount, string? Currency)
{
    public Money ToMoney(string field)
    {
        if (Amount is not { } amount || Currency is null || !Money.IsIsoCurrencyCode(Currency))
            throw DomainException.Invalid(field);
        return new Money(amount, Currency);
    }
}

/// <summary>Schema offerSummary (EP-030, EP-035, EP-037). <c>photoUrl</c>: the cover, from the article photos (D75).</summary>
public sealed record OfferSummaryView(
    Guid Id, string Title, string? CategoryName, OfferType Type, Modality Modality, PricingMode PricingMode, Money? Price, string? PhotoUrl);

/// <summary>EP-030: an offer in the provider's own list, with its status.</summary>
public sealed record MyOfferView(
    Guid Id, string Title, string? CategoryName, OfferType Type, Modality Modality, PricingMode PricingMode, Money? Price, string Currency, string? PhotoUrl,
    OfferStatus Status, string? RejectionReason, int ItemCount, DateTimeOffset UpdatedAt);

public sealed record OfferAttributeView(Guid DefinitionId, string Name, string Value);

/// <summary>Schema offerItem.</summary>
public sealed record OfferItemView(Guid Id, string Designation, Money Price, bool Available, string? PhotoUrl);

/// <summary>Schema offer: the whole offer, for its owner (answers of EP-026 to EP-029, EP-087, EP-088).</summary>
public sealed record OfferView(
    Guid Id, Guid CategoryId, string? CategoryName, string Title, string Description, OfferType Type, Modality Modality,
    PricingMode PricingMode, Money? Price, string Currency, Money? DeliveryFee, IReadOnlyList<HandoverMode> HandoverModes,
    OfferStatus Status, string? RejectionReason, IReadOnlyList<OfferAttributeView> Attributes, IReadOnlyList<OfferItemView> Items,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>Schema providerSummary. Never a phone number, an e-mail or the home district.</summary>
public sealed record ProviderSummaryView(
    Guid Id, string BusinessName, VerificationLevel Level, decimal? Rating, int ReviewCount, string? City, string? Quartier,
    decimal? CompletionRate, string? AvatarUrl)
{
    // The completion rate (OP-24) and the avatar (OP-39) are not there yet.
    public static ProviderSummaryView Of(ProviderCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new(card.Id, card.BusinessName, card.Level, card.Rating, card.ReviewCount, card.City, card.Quartier, null, null);
    }
}

public sealed record OfferDetailOffer(
    Guid Id, string Title, string? CategoryName, OfferType Type, Modality Modality, PricingMode PricingMode, Money? Price, string? PhotoUrl,
    string Description, IReadOnlyList<string> PhotoUrls, IReadOnlyList<OfferAttributeView> Attributes, Money? DeliveryFee,
    IReadOnlyList<HandoverMode> HandoverModes, OfferStatus? Status, Money? PlatformDeliveryFee = null);

public sealed record SlotView(Guid Id, DateTimeOffset Start, DateTimeOffset End);

/// <summary>Schema offerDetail (EP-037).</summary>
public sealed record OfferDetailView(OfferDetailOffer Offer, ProviderSummaryView Provider, IReadOnlyList<OfferItemView> Items, IReadOnlyList<SlotView> FreeSlots);

/// <summary>Schema offerSearchItem (EP-035).</summary>
public sealed record OfferSearchItemView(OfferSummaryView Offer, ProviderSummaryView Provider, double? DistanceKm);

public static class OfferViews
{
    public static async Task<OfferView> OwnerAsync(ICatalogDb db, OfferPhotos photos, Offer offer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(photos);
        ArgumentNullException.ThrowIfNull(offer);
        var categoryName = await db.Categories.Where(c => c.Id == offer.CategoryId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);
        return new OfferView(offer.Id, offer.CategoryId, categoryName, offer.Title, offer.Description, offer.Type, offer.Modality,
            offer.PricingMode, offer.Price, offer.Currency, offer.DeliveryFee, offer.HandoverModes, offer.Status, offer.RejectionReason,
            await AttributesAsync(db, offer, cancellationToken),
            offer.Items.OrderBy(i => i.CreatedAt).Select(i => photos.Item(i, offer.Currency)).ToList(),
            offer.CreatedAt, offer.ModifiedAt);
    }

    public static async Task<IReadOnlyList<OfferAttributeView>> AttributesAsync(ICatalogDb db, Offer offer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(offer);
        if (offer.Attributes.Count == 0)
            return [];
        var ids = offer.Attributes.Select(a => a.DefinitionId).ToList();
        var names = await db.AttributeDefinitions.Where(d => ids.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken);
        return offer.Attributes.Select(a => new OfferAttributeView(a.DefinitionId, names.GetValueOrDefault(a.DefinitionId, string.Empty), a.Value)).ToList();
    }

    public static Task<Dictionary<Guid, string>> CategoryNamesAsync(ICatalogDb db, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var list = ids.Distinct().ToList();
        return db.Categories.Where(c => list.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
    }
}

/// <summary>
/// Offer pictures come from the article photos (D75): each article may carry one, the gallery lists them in the
/// article order, and the cover is the first photo of an available article (else the first photo). Links are
/// signed and short-lived (EP-114), so offers can be read without an account.
/// </summary>
public sealed class OfferPhotos(FileLinks links)
{
    public string? Url(Guid? fileId) => fileId is { } id ? $"/{Policies.ApiBase}/files/content/{links.Create(id).Token}" : null;

    public OfferItemView Item(OfferItem item, string currency)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(item.Id, item.Designation, new Money(item.Price, currency), item.Available, Url(item.PhotoFileId));
    }

    public IReadOnlyList<string> Gallery(Offer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        return offer.Items.OrderBy(i => i.CreatedAt).ThenBy(i => i.Id).Where(i => i.PhotoFileId is not null).Select(i => Url(i.PhotoFileId)!).ToList();
    }

    public string? Cover(Offer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        var withPhoto = offer.Items.OrderBy(i => i.CreatedAt).ThenBy(i => i.Id).Where(i => i.PhotoFileId is not null).ToList();
        return Url((withPhoto.FirstOrDefault(i => i.Available) ?? withPhoto.FirstOrDefault())?.PhotoFileId);
    }

    public OfferSummaryView Summary(Offer offer, string? categoryName)
    {
        ArgumentNullException.ThrowIfNull(offer);
        return new(offer.Id, offer.Title, categoryName, offer.Type, offer.Modality, offer.PricingMode, offer.Price, Cover(offer));
    }
}
