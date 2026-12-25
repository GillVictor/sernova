using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>Pays (dictionary): a country where ServNova runs, with its currency and phone prefix.</summary>
public sealed class Country : Entity
{
    private Country()
    {
    }

    public Country(TimeProvider clock, string code, string name, string currency, string phonePrefix, IReadOnlyList<MobileMoneyOperator> mobileOperators)
        : base(clock)
    {
        Code = code;
        Name = name;
        Currency = currency;
        PhonePrefix = phonePrefix;
        MobileOperators = [.. mobileOperators];
        Active = true;
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string Currency { get; private set; } = null!;

    public string PhonePrefix { get; private set; } = null!;

    /// <summary>The Mobile Money operators of the country (D92): MTN and Airtel in Congo, MTN and Orange in Cameroon.</summary>
    public IReadOnlyList<MobileMoneyOperator> MobileOperators { get; private set; } = [];

    public bool Active { get; private set; }

    /// <summary>Follows the reference data (countries.csv).</summary>
    public void SetMobileOperators(TimeProvider clock, IReadOnlyList<MobileMoneyOperator> mobileOperators)
    {
        ArgumentNullException.ThrowIfNull(mobileOperators);
        if (MobileOperators.SequenceEqual(mobileOperators))
            return;
        MobileOperators = [.. mobileOperators];
        Touch(clock);
    }
}
