using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Contracts;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Features.Offers;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.SharedKernel;

namespace ServNova.Modules.Catalog.Features.Services;

/// <summary>Implements <see cref="IRequestAudience"/> from the providers' services and the offers' coverage rules (D70).</summary>
public sealed class RequestAudience(ICatalogDb db, IProviderDirectory providers) : IRequestAudience
{
    public async Task<ServiceInfo?> ServiceAsync(Guid categoryId, CancellationToken cancellationToken = default)
    {
        var category = await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == categoryId, cancellationToken);
        if (category is null)
            return null;
        if (!category.Active)
            throw new DomainException("CATEGORY_INACTIVE");
        if (await db.Categories.AnyAsync(c => c.ParentId == categoryId, cancellationToken))
            throw new DomainException("CATEGORY_NOT_LEAF");
        return new ServiceInfo(category.Id, category.Name);
    }

    public async Task<IReadOnlyList<Guid>> EligibleProvidersAsync(Guid categoryId, LocationPoint? place, string? countryCode, CancellationToken cancellationToken = default)
    {
        var ids = await db.ProviderServices.AsNoTracking().Where(s => s.CategoryId == categoryId).Select(s => s.ProviderId).Distinct().ToListAsync(cancellationToken);
        var cards = await providers.CardsAsync(ids, cancellationToken);
        return cards.Values.Where(c => c.Status == ProfileStatus.Actif && Covers(c, place, countryCode)).Select(c => c.Id).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ServicesOfAsync(Guid providerId, CancellationToken cancellationToken = default) =>
        await db.ProviderServices.AsNoTracking().Where(s => s.ProviderId == providerId).Select(s => s.CategoryId).ToListAsync(cancellationToken);

    public async Task<bool> IsEligibleAsync(Guid providerId, Guid categoryId, LocationPoint? place, string? countryCode, CancellationToken cancellationToken = default)
    {
        if (!await db.ProviderServices.AnyAsync(s => s.ProviderId == providerId && s.CategoryId == categoryId, cancellationToken))
            return false;
        var card = (await providers.CardsAsync([providerId], cancellationToken)).GetValueOrDefault(providerId);
        return card is { Status: ProfileStatus.Actif } && Covers(card, place, countryCode);
    }

    /// <summary>A place is reached as a home service would be; without a place, every provider of the service in the client's country.</summary>
    public bool Covers(ProviderCard provider, LocationPoint? place, string? countryCode)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (place is null)
            return CountryFilter.Matches(countryCode, provider);
        var distance = provider.Point is { } home ? Coverage.DistanceKm(home.Latitude, home.Longitude, place.Latitude, place.Longitude) : (double?)null;
        return Coverage.Covers(provider, Modality.ADomicile, place, distance);
    }
}
