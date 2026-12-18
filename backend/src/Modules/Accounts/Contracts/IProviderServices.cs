namespace ServNova.Modules.Accounts.Contracts;

/// <summary>A service of a provider: a leaf category of the catalogue, with its path.</summary>
public sealed record ProviderServiceInfo(Guid Id, string Name, string Path);

/// <summary>
/// The services of a provider live in the Catalog module, which depends on Accounts (architecture rules).
/// Catalog implements this interface so that Accounts can activate a provider with its services in one
/// transaction (same database context) without depending on Catalog.
/// </summary>
public interface IProviderServices
{
    /// <summary>Checks 1 to 3 active leaf categories and stages the change; the caller saves.</summary>
    Task ReplaceAsync(Guid providerId, IReadOnlyCollection<Guid> serviceIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<ProviderServiceInfo>> ListAsync(Guid providerId, CancellationToken cancellationToken);
}

/// <summary>
/// The published offers of a provider (schema offerSummary), implemented by Catalog for the public profile
/// (EP-019). Typed as objects: Accounts shows them without knowing the catalogue's types.
/// </summary>
public interface IProviderOffers
{
    Task<IReadOnlyList<object>> PublishedAsync(Guid providerId, CancellationToken cancellationToken);
}
