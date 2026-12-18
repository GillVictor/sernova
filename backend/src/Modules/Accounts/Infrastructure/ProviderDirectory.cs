using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;

namespace ServNova.Modules.Accounts.Infrastructure;

public sealed class ProviderDirectory(IAccountsDb db) : IProviderDirectory
{
    public Task<ProviderInfo?> FindAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.ProviderProfiles.Where(p => p.Id == userId)
            .Select(p => new ProviderInfo(p.Id, p.Status, p.Level))
            .SingleOrDefaultAsync(cancellationToken);
}
