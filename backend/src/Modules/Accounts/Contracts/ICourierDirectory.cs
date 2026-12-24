using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Contracts;

/// <summary>What the deliveries need to know of a courier (D60, D61): status and coverage. <see cref="Point"/> is never returned.</summary>
public sealed record CourierCard(Guid Id, string DisplayName, ProfileStatus Status, LocationPoint? Point, CoverageMode CoverageMode, int? RadiusKm);

/// <summary>The couriers, for the Transactions module (deliveries, lot 7).</summary>
public interface ICourierDirectory
{
    Task<CourierCard?> FindAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The active couriers whose coverage contains <paramref name="pickup"/> (state machine, section 6).</summary>
    Task<IReadOnlyList<Guid>> CoveringAsync(LocationPoint pickup, CancellationToken cancellationToken = default);
}

/// <summary>
/// The coverage rule shared by providers (search, requests) and couriers (deliveries). A reference given as coordinates
/// only has no city: the city and district modes then compare distances (15 km for a city, 3 km for a district), see D70.
/// </summary>
public static class CoverageRule
{
    private const double EarthRadiusKm = 6371.0;

    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double d) => d * Math.PI / 180.0;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public static bool Covers(LocationPoint? home, CoverageMode mode, int? radiusKm, LocationPoint? place, double? distanceKm)
    {
        if (home is null)
            return false;
        return mode switch
        {
            CoverageMode.Pays => place is null || place.CountryCode == home.CountryCode,
            CoverageMode.Ville => place is not null ? place.CountryCode == home.CountryCode && place.CityKey == home.CityKey : distanceKm <= 15,
            CoverageMode.Quartier => place is not null
                ? place.CityKey == home.CityKey && place.DistrictKey is not null && place.DistrictKey == home.DistrictKey
                : distanceKm <= 3,
            CoverageMode.Rayon => distanceKm is { } d && radiusKm is { } r && d <= r,
            _ => false,
        };
    }

    /// <summary>Same rule, for a place known by its locality: the distance comes from the two points.</summary>
    public static bool Covers(LocationPoint? home, CoverageMode mode, int? radiusKm, LocationPoint place)
    {
        ArgumentNullException.ThrowIfNull(place);
        var distance = home is null ? (double?)null : DistanceKm(home.Latitude, home.Longitude, place.Latitude, place.Longitude);
        return Covers(home, mode, radiusKm, place, distance);
    }
}
