using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>
/// The tables of the Accounts module (schema <c>accounts</c>), as only this module sees them (D64).
/// Implemented by the single database context of ServNova.Persistence; no other module uses it.
/// </summary>
public interface IAccountsDb
{
    DbSet<Country> Countries { get; }

    DbSet<Location> Locations { get; }

    DbSet<User> Users { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<SmsCode> SmsCodes { get; }

    DbSet<DeviceToken> DeviceTokens { get; }

    DbSet<Permission> Permissions { get; }

    DbSet<UserPermission> UserPermissions { get; }

    DbSet<ProviderProfile> ProviderProfiles { get; }

    DbSet<CourierProfile> CourierProfiles { get; }

    DbSet<Verification> Verifications { get; }

    /// <summary>Transactions and row locks (relational, provider-neutral).</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
