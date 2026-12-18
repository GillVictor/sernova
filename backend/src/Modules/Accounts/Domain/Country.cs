using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>Pays (dictionary): a country where ServNova runs, with its currency and phone prefix.</summary>
public sealed class Country : Entity
{
    private Country()
    {
    }

    public Country(TimeProvider clock, string code, string name, string currency, string phonePrefix)
        : base(clock)
    {
        Code = code;
        Name = name;
        Currency = currency;
        PhonePrefix = phonePrefix;
        Active = true;
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string Currency { get; private set; } = null!;

    public string PhonePrefix { get; private set; } = null!;

    public bool Active { get; private set; }
}
