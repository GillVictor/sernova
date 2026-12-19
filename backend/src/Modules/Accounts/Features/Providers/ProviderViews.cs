using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Features.Locations;
using ServNova.Modules.Accounts.Infrastructure;

namespace ServNova.Modules.Accounts.Features.Providers;

/// <summary>Schema <c>providerProfile</c>, for its owner only (the home location is never public).</summary>
public sealed record ProviderProfileView(
    Guid UserId,
    string BusinessName,
    string? Description,
    VerificationLevel Level,
    ProfileStatus Status,
    string? PortfolioUrl,
    string? VideoUrl,
    LocationView? WorkLocation,
    LocationView? HomeLocation,
    ActiveLocation ActiveLocation,
    CoverageMode CoverageMode,
    int? RadiusKm,
    string? WorkLandmark,
    IReadOnlyList<ProviderServiceInfo> Services,
    decimal? Rating,
    int ReviewCount,
    decimal? CompletionRate,
    int ProfileCompleteness,
    MobileMoneyOperator? MobileMoneyOperator = null,
    string? MobileMoneyNumber = null);

public static class ProviderViews
{
    public static async Task<ProviderProfileView> OwnerViewAsync(
        IAccountsDb db, IProviderServices services, Contracts.IReviewDirectory reviews, ProviderProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reviews);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);
        var ids = new[] { profile.WorkLocationId, profile.HomeLocationId }.OfType<Guid>().ToList();
        var locations = await LocationsAsync(db, ids, cancellationToken);
        var list = await services.ListAsync(profile.Id, cancellationToken);
        var rating = (await reviews.RatingsAsync([profile.Id], cancellationToken)).GetValueOrDefault(profile.Id) ?? Contracts.RatingSummary.None;
        // The completion rate (OP-24) is not computed yet.
        return new ProviderProfileView(profile.Id, profile.BusinessName, profile.Description, profile.Level, profile.Status,
            profile.PortfolioUrl, profile.VideoUrl,
            profile.WorkLocationId is { } w ? locations.GetValueOrDefault(w) : null,
            profile.HomeLocationId is { } h ? locations.GetValueOrDefault(h) : null,
            profile.ActiveLocation, profile.CoverageMode, profile.RadiusKm, profile.WorkLandmark,
            list, rating.Rating, rating.Count, null, profile.Completeness(list.Count), profile.MobileMoneyOperator, profile.MobileMoneyNumber);
    }

    public static async Task<Dictionary<Guid, LocationView>> LocationsAsync(IAccountsDb db, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return await db.Locations.Where(l => ids.Contains(l.Id))
            .Select(l => new LocationView(l.Id, l.City, l.District, l.Country!.Code))
            .ToDictionaryAsync(l => l.Id, cancellationToken);
    }
}
