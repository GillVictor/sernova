using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Infrastructure;

public sealed class CourierDirectory(IAccountsDb db) : ICourierDirectory
{
    public async Task<CourierCard?> FindAsync(Guid userId, CancellationToken cancellationToken = default) =>
        (await CardsAsync(db.CourierProfiles.Where(p => p.Id == userId), cancellationToken)).SingleOrDefault();

    public async Task<IReadOnlyList<Guid>> CoveringAsync(LocationPoint pickup, CancellationToken cancellationToken = default)
    {
        var cards = await CardsAsync(db.CourierProfiles.Where(p => p.Status == ProfileStatus.Actif), cancellationToken);
        return cards.Where(c => CoverageRule.Covers(c.Point, c.CoverageMode, c.RadiusKm, pickup)).Select(c => c.Id).ToList();
    }

    private async Task<List<CourierCard>> CardsAsync(IQueryable<CourierProfile> profiles, CancellationToken cancellationToken)
    {
        var rows = await profiles
            .Join(db.Users, p => p.Id, u => u.Id, (p, u) => new { p.Id, u.DisplayName, p.Status, p.LocationId, p.CoverageMode, p.RadiusKm })
            .ToListAsync(cancellationToken);
        var locationIds = rows.Select(r => r.LocationId).Distinct().ToList();
        var points = await db.Locations.Where(l => locationIds.Contains(l.Id))
            .Select(l => new LocationPoint(l.Id, l.Country!.Code, l.CityKeyValue, l.DistrictKey, (double)l.Latitude, (double)l.Longitude))
            .ToDictionaryAsync(l => l.Id, cancellationToken);
        return rows.Select(r => new CourierCard(r.Id, r.DisplayName, r.Status, points.GetValueOrDefault(r.LocationId), r.CoverageMode, r.RadiusKm)).ToList();
    }
}
