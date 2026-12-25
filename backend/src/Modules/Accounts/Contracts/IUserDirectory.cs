using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Contracts;

/// <summary>
/// What another module may know of a user: the name shown to the other party, the language of the texts sent to
/// them and the preferred payment mode (D62). the country of residence (D92). Never the phone number or the e-mail address.
/// </summary>
public sealed record UserCard(Guid Id, string DisplayName, string Language, PaymentMode? PreferredPaymentMode, string? CountryCode = null);

public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserCard>> CardsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>"District, City" (or the city alone) of each locality, for display.</summary>
    Task<IReadOnlyDictionary<Guid, string>> LocationLabelsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken cancellationToken = default);
}
