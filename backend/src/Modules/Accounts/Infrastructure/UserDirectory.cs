using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;

namespace ServNova.Modules.Accounts.Infrastructure;

public sealed class UserDirectory(IAccountsDb db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserCard>> CardsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
            return new Dictionary<Guid, UserCard>();
        return await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new UserCard(u.Id, u.DisplayName, u.Language, u.PreferredPaymentMode,
                db.Countries.Where(c => c.Id == u.CountryId).Select(c => c.Code).FirstOrDefault()))
            .ToDictionaryAsync(u => u.Id, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> LocationLabelsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        if (locationIds.Count == 0)
            return new Dictionary<Guid, string>();
        var rows = await db.Locations.AsNoTracking().Where(l => locationIds.Contains(l.Id))
            .Select(l => new { l.Id, l.City, l.District }).ToListAsync(cancellationToken);
        return rows.ToDictionary(l => l.Id, l => l.District is null ? l.City : $"{l.District}, {l.City}");
    }
}
