using ServNova.Modules.Accounts.Contracts;

namespace ServNova.Modules.Catalog.Contracts;

/// <summary>A service (active leaf category) as a request names it.</summary>
public sealed record ServiceInfo(Guid Id, string Name);

/// <summary>
/// Who sees a request of voie B (state machine, section 2): the active providers who have its service and whose
/// coverage contains its place. A request without a place (remote, or the whole country) reaches the whole country of its client (D92).
/// Eligibility is computed when read (EP-043), not frozen at publication.
/// </summary>
public interface IRequestAudience
{
    /// <summary>The service, if it is an active leaf (CATEGORY_NOT_LEAF, CATEGORY_INACTIVE otherwise); null if unknown.</summary>
    Task<ServiceInfo?> ServiceAsync(Guid categoryId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> EligibleProvidersAsync(Guid categoryId, LocationPoint? place, string? countryCode, CancellationToken cancellationToken = default);

    /// <summary>The services of a provider whose requests they may see.</summary>
    Task<IReadOnlyList<Guid>> ServicesOfAsync(Guid providerId, CancellationToken cancellationToken = default);

    /// <summary>True when the provider is active, has the service and covers the place.</summary>
    Task<bool> IsEligibleAsync(Guid providerId, Guid categoryId, LocationPoint? place, string? countryCode, CancellationToken cancellationToken = default);

    /// <summary>The coverage test alone, for a provider card already read (the feed filters many requests).</summary>
    bool Covers(ProviderCard provider, LocationPoint? place, string? countryCode);
}
