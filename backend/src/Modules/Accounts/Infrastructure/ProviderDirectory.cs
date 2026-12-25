using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Infrastructure;

public sealed class ProviderDirectory(IAccountsDb db, IReviewDirectory reviews) : IProviderDirectory, ILocationDirectory
{
    public async Task<PayeeAccount?> PayeeAccountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var provider = await db.ProviderProfiles.Where(p => p.Id == userId)
            .Select(p => new { p.MobileMoneyOperator, p.MobileMoneyNumber }).SingleOrDefaultAsync(cancellationToken);
        if (provider is { MobileMoneyOperator: { } op, MobileMoneyNumber: { } number })
            return new PayeeAccount(op, number);
        var courier = await db.CourierProfiles.Where(p => p.Id == userId)
            .Select(p => new { p.MobileMoneyOperator, p.MobileMoneyNumber }).SingleOrDefaultAsync(cancellationToken);
        return courier is { MobileMoneyOperator: { } cop, MobileMoneyNumber: { } cnumber } ? new PayeeAccount(cop, cnumber) : null;
    }

    public Task<ProviderInfo?> FindAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.ProviderProfiles.Where(p => p.Id == userId)
            .Select(p => new ProviderInfo(p.Id, p.Status, p.Level))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, ProviderCard>> CardsAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(providerIds);
        if (providerIds.Count == 0)
            return new Dictionary<Guid, ProviderCard>();
        var profiles = await db.ProviderProfiles.Where(p => providerIds.Contains(p.Id)).ToListAsync(cancellationToken);
        var locationIds = profiles.Select(p => p.ActiveLocationId).OfType<Guid>().Distinct().ToList();
        var locations = await db.Locations.Where(l => locationIds.Contains(l.Id))
            .Select(l => new { l.Id, l.City, l.District, l.CityKeyValue, l.DistrictKey, l.Latitude, l.Longitude, l.Country!.Code, l.Country.Currency })
            .ToDictionaryAsync(l => l.Id, cancellationToken);

        // Working from home: only the city is public, so its centre stands for the quarter (S1-06, D92).
        var homeCities = profiles.Where(p => p.ActiveLocation == ActiveLocation.Domicile && p.ActiveLocationId is not null)
            .Select(p => locations.GetValueOrDefault(p.ActiveLocationId!.Value)?.CityKeyValue).OfType<string>().Distinct().ToList();
        var cities = homeCities.Count == 0
            ? []
            : await db.Locations.Where(l => l.DistrictKey == null && homeCities.Contains(l.CityKeyValue))
                .Select(l => new LocationPoint(l.Id, l.Country!.Code, l.CityKeyValue, null, (double)l.Latitude, (double)l.Longitude))
                .ToListAsync(cancellationToken);

        var ratings = await reviews.RatingsAsync(profiles.Select(p => p.Id).ToList(), cancellationToken);
        var cards = new Dictionary<Guid, ProviderCard>();
        foreach (var p in profiles)
        {
            var l = p.ActiveLocationId is { } id ? locations.GetValueOrDefault(id) : null;
            var point = l is null ? null : new LocationPoint(l.Id, l.Code, l.CityKeyValue, l.DistrictKey, (double)l.Latitude, (double)l.Longitude);
            // Working from home: the city only, never the district of the home (S1-06).
            var quartier = p.ActiveLocation == ActiveLocation.Domicile ? null : l?.District;
            var rating = ratings.GetValueOrDefault(p.Id) ?? RatingSummary.None;
            cards[p.Id] = new ProviderCard(p.Id, p.BusinessName, p.Level, p.Status, l?.City, quartier, point, p.CoverageMode, p.RadiusKm, l?.Currency,
                rating.Rating, rating.Count)
            {
                PublicPoint = p.ActiveLocation == ActiveLocation.Domicile && point?.DistrictKey is not null
                    ? cities.SingleOrDefault(c => c.CountryCode == point.CountryCode && c.CityKey == point.CityKey)
                    : point,
            };
        }

        return cards;
    }

    public async Task<IReadOnlyList<Guid>> ActiveProviderIdsAsync(CancellationToken cancellationToken = default) =>
        await db.ProviderProfiles.Where(p => p.Status == ProfileStatus.Actif).Select(p => p.Id).ToListAsync(cancellationToken);

    async Task<LocationPoint?> ILocationDirectory.FindAsync(Guid locationId, CancellationToken cancellationToken) =>
        await db.Locations.Where(l => l.Id == locationId)
            .Select(l => new LocationPoint(l.Id, l.Country!.Code, l.CityKeyValue, l.DistrictKey, (double)l.Latitude, (double)l.Longitude))
            .SingleOrDefaultAsync(cancellationToken);
}
