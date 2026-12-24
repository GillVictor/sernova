using ServNova.SharedKernel;

namespace ServNova.Modules.Catalog.Domain;

#pragma warning disable CA1707 // enumeration values are the dictionary's, used as is in the API
/// <summary>TypeOffre (dictionary).</summary>
public enum OfferType { Service, Bien }

/// <summary>Modalite (dictionary): where the work is done. EnLocal = at the provider's place or shop.</summary>
public enum Modality { ADistance, ADomicile, EnLocal }

/// <summary>ModePrix (dictionary).</summary>
public enum PricingMode { Fixe, Horaire, SurDevis }

/// <summary>StatutOffre (dictionary). EnVerification: the provider covers the whole country (D58).</summary>
public enum OfferStatus { Brouillon, EnVerification, Publiee, Desactivee }

/// <summary>ModeRemise (dictionary): how a good reaches the client.</summary>
public enum HandoverMode { RetraitClient, LivraisonVendeur, LivraisonPlateforme }
#pragma warning restore CA1707

/// <summary>What a provider writes in an offer; checked as a whole by <see cref="Offer"/>.</summary>
public sealed record OfferTerms(
    Guid CategoryId,
    string Title,
    string Description,
    OfferType Type,
    Modality Modality,
    PricingMode PricingMode,
    Money? Price,
    string Currency,
    Money? DeliveryFee,
    IReadOnlyCollection<HandoverMode> HandoverModes);

/// <summary>
/// Offre (dictionary). The status only changes through <see cref="Publish"/>, <see cref="Deactivate"/>,
/// <see cref="Approve"/> and <see cref="Reject"/>. Prices are integers in the smallest unit of the currency.
/// A prestation keeps the conditions frozen at its birth: changing an offer never changes a prestation.
/// </summary>
public sealed class Offer : Entity
{
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 2000;
    public const int MaxRejectionLength = 500;

    private readonly List<OfferAttributeValue> _attributes = [];
    private readonly List<OfferItem> _items = [];

    private Offer()
    {
    }

    public Offer(TimeProvider clock, Guid providerId, OfferTerms terms)
        : base(clock)
    {
        ProviderId = providerId;
        Status = OfferStatus.Brouillon;
        Apply(clock, terms);
    }

    public Guid ProviderId { get; private set; }

    public Guid CategoryId { get; private set; }

    public string Title { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    public OfferType Type { get; private set; }

    public Modality Modality { get; private set; }

    public PricingMode PricingMode { get; private set; }

    /// <summary>Null when the price is on quotation (SurDevis).</summary>
    public long? PriceAmount { get; private set; }

    /// <summary>ISO 4217, the currency of the provider's country by default.</summary>
    public string Currency { get; private set; } = null!;

    /// <summary>Indicative delivery fee of a good, in <see cref="Currency"/>.</summary>
    public long? DeliveryFeeAmount { get; private set; }

    public List<HandoverMode> HandoverModes { get; private set; } = [];

    public OfferStatus Status { get; private set; }

    /// <summary>Why an administrator refused the offer (EP-088); cleared at the next publication.</summary>
    public string? RejectionReason { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public IReadOnlyList<OfferAttributeValue> Attributes => _attributes;

    public IReadOnlyList<OfferItem> Items => _items;

    public Money? Price => PriceAmount is { } a ? new Money(a, Currency) : null;

    public Money? DeliveryFee => DeliveryFeeAmount is { } a ? new Money(a, Currency) : null;

    public bool IsGood => Type == OfferType.Bien;

    /// <summary>EP-027. Refused while an administrator is reviewing the offer.</summary>
    public void Change(TimeProvider clock, OfferTerms terms)
    {
        if (Status == OfferStatus.EnVerification)
            throw new DomainException("OFFER_LOCKED");
        if (terms is not null && terms.Type != Type && _items.Count > 0)
            throw DomainException.Invalid("type");
        Apply(clock, terms!);
    }

    private void Apply(TimeProvider clock, OfferTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var title = (terms.Title ?? string.Empty).Trim();
        var description = (terms.Description ?? string.Empty).Trim();
        if (title.Length is 0 or > MaxTitleLength)
            throw DomainException.Invalid("title", title.Length == 0 ? FieldCodes.Required : FieldCodes.TooLong);
        if (description.Length is 0 or > MaxDescriptionLength)
            throw DomainException.Invalid("description", description.Length == 0 ? FieldCodes.Required : FieldCodes.TooLong);
        if (terms.Currency is not { Length: 3 } || !terms.Currency.All(char.IsAsciiLetterUpper))
            throw DomainException.Invalid("currency");

        long? price = null;
        if (terms.PricingMode == PricingMode.SurDevis)
        {
            if (terms.Price is not null)
                throw DomainException.Invalid("price");
        }
        else
        {
            if (terms.Price is not { } p)
                throw DomainException.Invalid("price", FieldCodes.Required);
            if (p.Currency != terms.Currency || p.Amount <= 0)
                throw DomainException.Invalid("price");
            price = p.Amount;
        }

        long? fee = null;
        var modes = terms.HandoverModes?.Distinct().OrderBy(m => m).ToList() ?? [];
        if (terms.Type == OfferType.Bien)
        {
            if (modes.Count == 0)
                throw DomainException.Invalid("handoverModes", FieldCodes.Required);
            if (terms.DeliveryFee is { } f)
            {
                if (f.Currency != terms.Currency || f.Amount < 0)
                    throw DomainException.Invalid("deliveryFee");
                fee = f.Amount;
            }
        }
        else if (modes.Count > 0 || terms.DeliveryFee is not null)
        {
            // A service has no handover: only goods are handed over or delivered.
            throw DomainException.Invalid(modes.Count > 0 ? "handoverModes" : "deliveryFee");
        }

        CategoryId = terms.CategoryId;
        Title = title;
        Description = description;
        Type = terms.Type;
        Modality = terms.Modality;
        PricingMode = terms.PricingMode;
        PriceAmount = price;
        Currency = terms.Currency;
        DeliveryFeeAmount = fee;
        HandoverModes = modes;
        Touch(clock);
    }

    /// <summary>Replaces the characteristics (D59: optional, checked by the caller against the category).</summary>
    public void SetAttributes(TimeProvider clock, IEnumerable<(Guid DefinitionId, string Value)> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _attributes.Clear();
        foreach (var (definitionId, value) in values)
            _attributes.Add(new OfferAttributeValue(Id, definitionId, value));
        Touch(clock);
    }

    /// <summary>EP-031. Only a good has articles.</summary>
    public OfferItem AddItem(TimeProvider clock, string designation, Money price, bool available)
    {
        if (!IsGood)
            throw new DomainException("OFFER_NOT_A_GOOD");
        if (price.Currency != Currency)
            throw DomainException.Invalid("price");
        var item = new OfferItem(clock, Id, designation, price.Amount, available);
        _items.Add(item);
        Touch(clock);
        return item;
    }

    /// <summary>
    /// EP-028, from Brouillon or Desactivee. A provider covering the whole country waits for an administrator
    /// (EnVerification, D58); otherwise the offer is published at once.
    /// </summary>
    public void Publish(TimeProvider clock, bool needsReview)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status is not (OfferStatus.Brouillon or OfferStatus.Desactivee))
            throw new DomainException("INVALID_TRANSITION");
        if (IsGood && !_items.Any(i => i.Available))
            throw new DomainException("OFFER_INCOMPLETE");
        Status = needsReview ? OfferStatus.EnVerification : OfferStatus.Publiee;
        RejectionReason = null;
        if (Status == OfferStatus.Publiee)
            PublishedAt = clock.GetUtcNow();
        Touch(clock);
    }

    /// <summary>EP-029, from Publiee or EnVerification.</summary>
    public void Deactivate(TimeProvider clock)
    {
        if (Status is not (OfferStatus.Publiee or OfferStatus.EnVerification))
            throw new DomainException("INVALID_TRANSITION");
        Status = OfferStatus.Desactivee;
        Touch(clock);
    }

    /// <summary>EP-087 (offers.review): EnVerification to Publiee.</summary>
    public void Approve(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status != OfferStatus.EnVerification)
            throw new DomainException("INVALID_TRANSITION");
        Status = OfferStatus.Publiee;
        PublishedAt = clock.GetUtcNow();
        Touch(clock);
    }

    /// <summary>EP-088 (offers.review): EnVerification back to Brouillon, with the reason shown to the provider.</summary>
    public void Reject(TimeProvider clock, string reason)
    {
        if (Status != OfferStatus.EnVerification)
            throw new DomainException("INVALID_TRANSITION");
        reason = (reason ?? string.Empty).Trim();
        if (reason.Length is 0 or > MaxRejectionLength)
            throw DomainException.Invalid("reason", reason.Length == 0 ? FieldCodes.Required : FieldCodes.TooLong);
        Status = OfferStatus.Brouillon;
        RejectionReason = reason;
        Touch(clock);
    }
}

/// <summary>ValeurAttribut (dictionary): one characteristic of an offer, unique per definition.</summary>
public sealed class OfferAttributeValue
{
    public const int MaxValueLength = 255;

    private OfferAttributeValue()
    {
    }

    internal OfferAttributeValue(Guid offerId, Guid definitionId, string value)
    {
        OfferId = offerId;
        DefinitionId = definitionId;
        Value = value;
    }

    public Guid OfferId { get; private set; }

    public Guid DefinitionId { get; private set; }

    public string Value { get; private set; } = null!;
}

/// <summary>Article (dictionary): an article of a good. Stock is not managed: available or not (D13).</summary>
public sealed class OfferItem : Entity
{
    public const int MaxDesignationLength = 120;

    private OfferItem()
    {
    }

    internal OfferItem(TimeProvider clock, Guid offerId, string designation, long price, bool available)
        : base(clock)
    {
        OfferId = offerId;
        Rename(clock, designation);
        Reprice(clock, price);
        Available = available;
    }

    public Guid OfferId { get; private set; }

    public string Designation { get; private set; } = null!;

    /// <summary>Unit price, in the currency of the offer.</summary>
    public long Price { get; private set; }

    public bool Available { get; private set; }

    public Guid? PhotoFileId { get; private set; }

    public void Rename(TimeProvider clock, string designation)
    {
        designation = (designation ?? string.Empty).Trim();
        if (designation.Length is 0 or > MaxDesignationLength)
            throw DomainException.Invalid("designation", designation.Length == 0 ? FieldCodes.Required : FieldCodes.TooLong);
        Designation = designation;
        Touch(clock);
    }

    public void Reprice(TimeProvider clock, long price)
    {
        if (price <= 0)
            throw DomainException.Invalid("price");
        Price = price;
        Touch(clock);
    }

    public void SetAvailable(TimeProvider clock, bool available)
    {
        Available = available;
        Touch(clock);
    }

    public void SetPhoto(TimeProvider clock, Guid? fileId)
    {
        PhotoFileId = fileId;
        Touch(clock);
    }
}
