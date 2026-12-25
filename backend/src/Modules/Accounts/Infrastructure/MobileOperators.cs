using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>Implements <see cref="IMobileOperators"/> from the country list (countries.csv).</summary>
public sealed class MobileOperators(IAccountsDb db) : IMobileOperators
{
    public async Task EnsureAsync(MobileMoneyOperator mobileOperator, string number, string operatorField, string numberField, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(number);
        var countries = await db.Countries.AsNoTracking().Where(c => c.Active).ToListAsync(cancellationToken);
        var country = countries.Where(c => number.StartsWith(c.PhonePrefix, StringComparison.Ordinal)).MaxBy(c => c.PhonePrefix.Length)
            ?? throw DomainException.Invalid(numberField);
        if (!country.MobileOperators.Contains(mobileOperator))
            throw DomainException.Invalid(operatorField, FieldCodes.NotAllowed);
    }
}
