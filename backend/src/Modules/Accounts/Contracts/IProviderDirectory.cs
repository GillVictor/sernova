using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Contracts;

/// <summary>What another module may know of a provider (public interface of Accounts, architecture rules).</summary>
public sealed record ProviderInfo(Guid UserId, ProfileStatus Status, VerificationLevel Level);

/// <summary>
/// A point of the locality list, for distance and coverage. City and district keys compare places without
/// worrying about case or accents.
/// </summary>
public sealed record LocationPoint(Guid Id, string CountryCode, string CityKey, string? DistrictKey, double Latitude, double Longitude);

/// <summary>
/// What the catalogue shows of a provider next to an offer (schema providerSummary) and what it needs to
/// apply the coverage. <see cref="City"/> and <see cref="Quartier"/> are public: a provider working from
/// home shows the city only (S1-06). <see cref="Point"/> is for computations only and is never returned.
/// The rating comes from the published reviews (lot 5).
/// </summary>
public sealed record ProviderCard(
    Guid Id,
    string BusinessName,
    VerificationLevel Level,
    ProfileStatus Status,
    string? City,
    string? Quartier,
    LocationPoint? Point,
    CoverageMode CoverageMode,
    int? RadiusKm,
    string? Currency,
    decimal? Rating = null,
    int ReviewCount = 0)
{
    /// <summary>
    /// The point that may be shown (map, distance): <see cref="Point"/>, or the centre of the city for a provider
    /// working from home, whose quarter stays private (S1-06, D92).
    /// </summary>
    public LocationPoint? PublicPoint { get; init; }
}

/// <summary>Where a beneficiary receives Mobile Money (provider or courier profile). Shown only to a client who owes them a payment.</summary>
public sealed record PayeeAccount(MobileMoneyOperator Operator, string Number);

public interface IProviderDirectory
{
    /// <summary>The Mobile Money account of a provider or a courier, if they gave one.</summary>
    Task<PayeeAccount?> PayeeAccountAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<ProviderInfo?> FindAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The cards of the given providers, whatever their status (the caller filters).</summary>
    Task<IReadOnlyDictionary<Guid, ProviderCard>> CardsAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken = default);

    /// <summary>The providers whose profile is active (search candidates).</summary>
    Task<IReadOnlyList<Guid>> ActiveProviderIdsAsync(CancellationToken cancellationToken = default);
}

public interface ILocationDirectory
{
    Task<LocationPoint?> FindAsync(Guid locationId, CancellationToken cancellationToken = default);
}
