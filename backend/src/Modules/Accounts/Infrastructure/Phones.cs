using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>Phone numbers in E.164, sent as is by the client (OP-33c), with the prefix of an active country.</summary>
public static partial class Phones
{
    [GeneratedRegex(@"^\+[1-9][0-9]{6,14}$")]
    public static partial Regex E164();

    /// <summary>Returns the active country whose prefix starts the number, or refuses the field <c>phone</c>.</summary>
    public static async Task<Country> CountryOfAsync(IAccountsDb db, string phone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (!E164().IsMatch(phone))
            throw DomainException.Invalid("phone");
        var countries = await db.Countries.Where(c => c.Active).ToListAsync(cancellationToken);
        return countries.Where(c => phone.StartsWith(c.PhonePrefix, StringComparison.Ordinal)).MaxBy(c => c.PhonePrefix.Length)
            ?? throw DomainException.Invalid("phone");
    }
}
