using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Contracts;

/// <summary>Which Mobile Money operators run in the country of a number (D92).</summary>
public interface IMobileOperators
{
    /// <summary>
    /// Refuses a number outside the active countries (<paramref name="numberField"/>, INVALID) and an operator the
    /// country of the number does not have (<paramref name="operatorField"/>, NOT_ALLOWED), for example Airtel in Cameroon.
    /// </summary>
    Task EnsureAsync(MobileMoneyOperator mobileOperator, string number, string operatorField, string numberField, CancellationToken cancellationToken = default);
}
