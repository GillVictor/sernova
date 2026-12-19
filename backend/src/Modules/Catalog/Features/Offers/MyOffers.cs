using System.Globalization;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Platform.Files;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Offers;

public sealed record AttributeInput(Guid DefinitionId, string? Value);

/// <summary>Body of EP-026. Amounts are <c>{amount, currency}</c> (contract, "Montants en entrée").</summary>
public sealed record CreateOfferRequest(
    Guid? CategoryId,
    string? Title,
    string? Description,
    OfferType? Type,
    Modality? Modality,
    PricingMode? PricingMode,
    MoneyInput? Price,
    string? Currency,
    MoneyInput? DeliveryFee,
    IReadOnlyList<HandoverMode>? HandoverModes,
    IReadOnlyList<AttributeInput>? Attributes);

public sealed class CreateOfferValidator : AbstractValidator<CreateOfferRequest>
{
    public CreateOfferValidator()
    {
        RuleFor(r => r.CategoryId).NotNull();
        RuleFor(r => r.Title).NotEmpty().MaximumLength(Offer.MaxTitleLength);
        RuleFor(r => r.Description).NotEmpty().MaximumLength(Offer.MaxDescriptionLength);
        RuleFor(r => r.Type).NotNull();
        RuleFor(r => r.Modality).NotNull();
        RuleFor(r => r.PricingMode).NotNull();
        RuleFor(r => r.Attributes).Must(a => a is null || a.Select(x => x.DefinitionId).Distinct().Count() == a.Count)
            .WithErrorCode(FieldCodes.Duplicate);
    }
}

/// <summary>Body of EP-027: absent = unchanged (contract, "PATCH et null").</summary>
public sealed record UpdateOfferRequest(
    Patch<Guid?> CategoryId,
    Patch<string?> Title,
    Patch<string?> Description,
    Patch<Modality?> Modality,
    Patch<PricingMode?> PricingMode,
    Patch<MoneyInput?> Price,
    Patch<MoneyInput?> DeliveryFee,
    Patch<IReadOnlyList<HandoverMode>?> HandoverModes,
    Patch<IReadOnlyList<AttributeInput>?> Attributes);

public sealed class UpdateOfferValidator : AbstractValidator<UpdateOfferRequest>
{
    public UpdateOfferValidator()
    {
        // A mandatory field sent as null is a validation error, not a deletion.
        RuleFor(r => r.CategoryId.Value).NotNull().When(r => r.CategoryId.IsSet).OverridePropertyName("categoryId");
        RuleFor(r => r.Title.Value).NotEmpty().MaximumLength(Offer.MaxTitleLength).When(r => r.Title.IsSet).OverridePropertyName("title");
        RuleFor(r => r.Description.Value).NotEmpty().MaximumLength(Offer.MaxDescriptionLength).When(r => r.Description.IsSet)
            .OverridePropertyName("description");
        RuleFor(r => r.Modality.Value).NotNull().When(r => r.Modality.IsSet).OverridePropertyName("modality");
        RuleFor(r => r.PricingMode.Value).NotNull().When(r => r.PricingMode.IsSet).OverridePropertyName("pricingMode");
    }
}

public sealed record CreateItemRequest(string? Designation, MoneyInput? Price, bool? Available, Guid? PhotoFileId);

public sealed class CreateItemValidator : AbstractValidator<CreateItemRequest>
{
    public CreateItemValidator()
    {
        RuleFor(r => r.Designation).NotEmpty().MaximumLength(OfferItem.MaxDesignationLength);
        RuleFor(r => r.Price).NotNull();
    }
}

public sealed record UpdateItemRequest(Patch<string?> Designation, Patch<MoneyInput?> Price, Patch<bool?> Available, Patch<Guid?> PhotoFileId);

/// <summary>
/// Rules shared by the provider's routes: who may act on an offer and what an offer may contain. The category
/// must be an active leaf among the provider's services (D55), at a verification level the provider has.
/// </summary>
public sealed class OfferRules(ICatalogDb db, ICurrentUser current, IProviderDirectory providers, IFileDirectory files)
{
    /// <summary>An article photo (D75): a file of the caller, sent with the purpose PhotoArticle.</summary>
    public async Task CheckPhotoAsync(Guid? fileId, CancellationToken cancellationToken)
    {
        if (fileId is not { } id)
            return;
        var file = await files.FindAsync(id, cancellationToken) ?? throw DomainException.Invalid("photoFileId");
        if (file.OwnerId != current.Id)
            throw new DomainException("FILE_NOT_OWNED");
        if (file.Purpose != FilePurpose.PhotoArticle)
            throw DomainException.Invalid("photoFileId", FieldCodes.NotAllowed);
    }

    public async Task<ProviderCard> ActiveProviderAsync(CancellationToken cancellationToken)
    {
        var cards = await providers.CardsAsync([current.Id], cancellationToken);
        var card = cards.GetValueOrDefault(current.Id) ?? throw new DomainException("PROFILE_NOT_FOUND");
        return card.Status == ProfileStatus.Actif ? card : throw new DomainException("PROFILE_NOT_ACTIVE");
    }

    /// <summary>The caller's own offer, with its items and characteristics. Another provider's offer: 403.</summary>
    public async Task<Offer> OwnOfferAsync(Guid id, CancellationToken cancellationToken)
    {
        var offer = await db.Offers.Include(o => o.Items).Include(o => o.Attributes)
            .SingleOrDefaultAsync(o => o.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        return offer.ProviderId == current.Id ? offer : throw new DomainException("FORBIDDEN");
    }

    public async Task CheckCategoryAsync(Guid categoryId, ProviderCard provider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == categoryId, cancellationToken)
            ?? throw DomainException.Invalid("categoryId");
        if (!category.Active)
            throw new DomainException("CATEGORY_INACTIVE");
        if (await db.Categories.AnyAsync(c => c.ParentId == categoryId, cancellationToken))
            throw new DomainException("CATEGORY_NOT_LEAF");
        if (!await db.ProviderServices.AnyAsync(s => s.ProviderId == provider.Id && s.CategoryId == categoryId, cancellationToken))
            throw DomainException.Invalid("categoryId", FieldCodes.NotAllowed); // not one of the provider's services
        if ((int)provider.Level < (int)category.MinVerificationLevel)
            throw new DomainException("VERIFICATION_LEVEL_TOO_LOW");
    }

    /// <summary>
    /// Characteristics are optional in V1 (D59): each one must belong to the category and match its type; a
    /// definition marked required is still enforced.
    /// </summary>
    public async Task<List<(Guid, string)>> CheckAttributesAsync(Guid categoryId, IReadOnlyList<AttributeInput>? input, CancellationToken cancellationToken)
    {
        var definitions = await db.AttributeDefinitions.Where(d => d.CategoryId == categoryId).ToDictionaryAsync(d => d.Id, cancellationToken);
        var values = new List<(Guid, string)>();
        foreach (var a in input ?? [])
        {
            var value = (a.Value ?? string.Empty).Trim();
            if (value.Length == 0)
                continue;
            if (!definitions.TryGetValue(a.DefinitionId, out var definition))
                throw DomainException.Invalid("attributes");
            if (value.Length > OfferAttributeValue.MaxValueLength || !Accepts(definition, value))
                throw DomainException.Invalid("attributes");
            values.Add((definition.Id, value));
        }

        if (definitions.Values.Any(d => d.Required && values.All(v => v.Item1 != d.Id)))
            throw new DomainException("ATTRIBUTE_REQUIRED");
        return values;
    }

    private static bool Accepts(AttributeDefinition definition, string value) => definition.ValueType switch
    {
        AttributeValueType.Nombre => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _),
        AttributeValueType.Booleen => value is "true" or "false",
        AttributeValueType.Liste => (definition.Options ?? string.Empty).Split(',').Any(o => string.Equals(o.Trim(), value, StringComparison.OrdinalIgnoreCase)),
        _ => true,
    };
}

/// <summary>EP-026: POST /offers. An active provider creates an offer, as a draft.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class CreateOfferEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, ICurrentUser current, OfferRules rules, IActionLog actionLog) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(CreateOfferRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = await rules.ActiveProviderAsync(cancellationToken);
        var categoryId = request.CategoryId!.Value;
        await rules.CheckCategoryAsync(categoryId, provider, cancellationToken);
        var attributes = await rules.CheckAttributesAsync(categoryId, request.Attributes, cancellationToken);
        var currency = request.Currency ?? provider.Currency ?? throw DomainException.Invalid("currency", FieldCodes.Required);

        var offer = new Offer(clock, current.Id, new OfferTerms(categoryId, request.Title!, request.Description!, request.Type!.Value,
            request.Modality!.Value, request.PricingMode!.Value, request.Price?.ToMoney("price"), currency,
            request.DeliveryFee?.ToMoney("deliveryFee"), request.HandoverModes ?? []));
        offer.SetAttributes(clock, attributes);
        db.Offers.Add(offer);
        actionLog.Record(new ActionRecord(current.Id, "offers.create", "offer", offer.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await OfferViews.OwnerAsync(db, photos, offer, cancellationToken));
    }
}

/// <summary>EP-027: PATCH /offers/{id}. Locked while an administrator reviews it (409 OFFER_LOCKED).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers")]
public sealed class UpdateOfferEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, ICurrentUser current, OfferRules rules, IActionLog actionLog) : ControllerBase
{
    [HttpPatch("{id:guid}")]
    public async Task<OfferView> Patch(Guid id, UpdateOfferRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var offer = await rules.OwnOfferAsync(id, cancellationToken);
        var categoryId = request.CategoryId.IsSet ? request.CategoryId.Value!.Value : offer.CategoryId;
        if (request.CategoryId.IsSet && categoryId != offer.CategoryId)
        {
            var provider = await rules.ActiveProviderAsync(cancellationToken);
            await rules.CheckCategoryAsync(categoryId, provider, cancellationToken);
        }

        offer.Change(clock, new OfferTerms(
            categoryId,
            request.Title.IsSet ? request.Title.Value! : offer.Title,
            request.Description.IsSet ? request.Description.Value! : offer.Description,
            offer.Type,
            request.Modality.IsSet ? request.Modality.Value!.Value : offer.Modality,
            request.PricingMode.IsSet ? request.PricingMode.Value!.Value : offer.PricingMode,
            request.Price.IsSet ? request.Price.Value?.ToMoney("price") : offer.Price,
            offer.Currency,
            request.DeliveryFee.IsSet ? request.DeliveryFee.Value?.ToMoney("deliveryFee") : offer.DeliveryFee,
            request.HandoverModes.IsSet ? request.HandoverModes.Value ?? [] : offer.HandoverModes));

        if (request.Attributes.IsSet || request.CategoryId.IsSet)
        {
            var input = request.Attributes.IsSet
                ? request.Attributes.Value
                : offer.Attributes.Select(a => new AttributeInput(a.DefinitionId, a.Value)).ToList();
            // A new category has other characteristics: the old values are dropped unless sent again.
            if (!request.Attributes.IsSet && categoryId != offer.CategoryId)
                input = [];
            offer.SetAttributes(clock, await rules.CheckAttributesAsync(categoryId, input, cancellationToken));
        }

        actionLog.Record(new ActionRecord(current.Id, "offers.update", "offer", offer.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return await OfferViews.OwnerAsync(db, photos, offer, cancellationToken);
    }
}

/// <summary>
/// EP-028: POST /offers/{id}/publish. A provider covering the whole country waits for an administrator
/// (EnVerification, D58). A good needs at least one available article (422 OFFER_INCOMPLETE).
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers")]
public sealed class PublishOfferEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, ICurrentUser current, OfferRules rules, IActionLog actionLog) : ControllerBase
{
    [HttpPost("{id:guid}/publish")]
    public async Task<OfferView> Post(Guid id, CancellationToken cancellationToken)
    {
        var offer = await rules.OwnOfferAsync(id, cancellationToken);
        var provider = await rules.ActiveProviderAsync(cancellationToken);
        await rules.CheckCategoryAsync(offer.CategoryId, provider, cancellationToken);
        offer.Publish(clock, needsReview: provider.CoverageMode == CoverageMode.Pays);
        actionLog.Record(new ActionRecord(current.Id, "offers.publish", "offer", offer.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return await OfferViews.OwnerAsync(db, photos, offer, cancellationToken);
    }
}

/// <summary>EP-029: POST /offers/{id}/deactivate.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers")]
public sealed class DeactivateOfferEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, ICurrentUser current, OfferRules rules, IActionLog actionLog) : ControllerBase
{
    [HttpPost("{id:guid}/deactivate")]
    public async Task<OfferView> Post(Guid id, CancellationToken cancellationToken)
    {
        var offer = await rules.OwnOfferAsync(id, cancellationToken);
        offer.Deactivate(clock);
        actionLog.Record(new ActionRecord(current.Id, "offers.deactivate", "offer", offer.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return await OfferViews.OwnerAsync(db, photos, offer, cancellationToken);
    }
}

/// <summary>EP-030: GET /offers/mine. The caller's offers, newest first, any status unless one is asked.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers/mine")]
public sealed class MyOffersEndpoint(ICatalogDb db, OfferPhotos photos, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<MyOfferView>> Get(OfferStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var query = db.Offers.AsNoTracking().Include(o => o.Items).Where(o => o.ProviderId == current.Id);
        if (status is not null)
            query = query.Where(o => o.Status == status);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var after))
                throw DomainException.Invalid("cursor");
            query = query.Where(o => o.Id.CompareTo(after) < 0);
        }

        var offers = await query.OrderByDescending(o => o.Id).Take(take + 1).ToListAsync(cancellationToken);
        var names = await OfferViews.CategoryNamesAsync(db, offers.Select(o => o.CategoryId), cancellationToken);
        var views = offers.Select(o => new MyOfferView(o.Id, o.Title, names.GetValueOrDefault(o.CategoryId), o.Type, o.Modality,
            o.PricingMode, o.Price, o.Currency, photos.Cover(o), o.Status, o.RejectionReason, o.Items.Count, o.ModifiedAt)).ToList();
        return CursorPage.From(views, take, v => v.Id.ToString());
    }
}

/// <summary>EP-031: POST /offers/{id}/items. Only a good has articles (422 OFFER_NOT_A_GOOD).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers")]
public sealed class CreateItemEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, OfferRules rules) : ControllerBase
{
    [HttpPost("{id:guid}/items")]
    public async Task<IActionResult> Post(Guid id, CreateItemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var offer = await rules.OwnOfferAsync(id, cancellationToken);
        var item = offer.AddItem(clock, request.Designation!, request.Price!.ToMoney("price"), request.Available ?? true);
        await rules.CheckPhotoAsync(request.PhotoFileId, cancellationToken);
        item.SetPhoto(clock, request.PhotoFileId);
        db.OfferItems.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, photos.Item(item, offer.Currency));
    }
}

/// <summary>EP-032: PATCH /offers/{id}/items/{itemId}, including the availability.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers")]
public sealed class UpdateItemEndpoint(ICatalogDb db, OfferPhotos photos, TimeProvider clock, OfferRules rules) : ControllerBase
{
    [HttpPatch("{id:guid}/items/{itemId:guid}")]
    public async Task<OfferItemView> Patch(Guid id, Guid itemId, UpdateItemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var offer = await rules.OwnOfferAsync(id, cancellationToken);
        var item = offer.Items.SingleOrDefault(i => i.Id == itemId) ?? throw new DomainException("NOT_FOUND");
        if (request.Designation.IsSet)
            item.Rename(clock, request.Designation.Value ?? string.Empty);
        if (request.Price.IsSet)
        {
            var price = (request.Price.Value ?? throw DomainException.Invalid("price", FieldCodes.Required)).ToMoney("price");
            if (price.Currency != offer.Currency)
                throw DomainException.Invalid("price");
            item.Reprice(clock, price.Amount);
        }

        if (request.Available.IsSet)
            item.SetAvailable(clock, request.Available.Value ?? throw DomainException.Invalid("available", FieldCodes.Required));
        if (request.PhotoFileId.IsSet)
        {
            await rules.CheckPhotoAsync(request.PhotoFileId.Value, cancellationToken);
            item.SetPhoto(clock, request.PhotoFileId.Value);
        }

        await db.SaveChangesAsync(cancellationToken);
        return photos.Item(item, offer.Currency);
    }
}
