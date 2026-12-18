using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;

namespace ServNova.Modules.Accounts.Features.MyAccount;

/// <summary>Schema <c>user</c>. Never the password hash. Only for the account holder or an administrator.</summary>
public sealed record UserView(
    Guid Id,
    string Phone,
    string? Email,
    string DisplayName,
    string Language,
    string? CountryCode,
    bool PhoneVerified,
    bool EmailVerified,
    PaymentMode? PreferredPaymentMode,
    DateTimeOffset CreatedAt)
{
    public static async Task<UserView> OfAsync(IAccountsDb db, User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(user);
        var countryCode = user.CountryId is null
            ? null
            : await db.Countries.Where(c => c.Id == user.CountryId).Select(c => c.Code).SingleOrDefaultAsync(cancellationToken);
        return new UserView(user.Id, user.Phone, user.Email, user.DisplayName, user.Language, countryCode,
            user.PhoneVerified, user.EmailVerified, user.PreferredPaymentMode, user.CreatedAt);
    }
}

/// <summary>Schema <c>account</c> (EP-009, D33).</summary>
public sealed record AccountView(UserView User, IReadOnlyList<Capacity> Capacities, ProfileStatus? ProviderStatus, ProfileStatus? CourierStatus, IReadOnlyList<string> Permissions);
